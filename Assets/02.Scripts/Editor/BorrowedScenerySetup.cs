using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Leap;

/// <summary>
/// 차경(借景) 인터랙션의 씬 오브젝트들을 한 번에 자동 생성/구성한다.
///
/// 메뉴: Tools > Borrowed Scenery > Setup Scene Objects
///
/// 생성 대상:
///   1. Mat_PaintingFrame_Summer (URP/Unlit Transparent + 그림액자_여름.jpg)
///   2. Mat_PaintingHalo (URP/Unlit Transparent 흰색)
///   3. PaintingFrame_Summer (Quad + Material + BoxCollider + Rigidbody + PaintingFrame.cs)
///   4. Halo (자식 Quad + Material)
///   5. PaintingSnapTarget (빈 GO)
///   6. BorrowedSceneryManager (빈 GO + BorrowedSceneryController + SceneryRevealSequence)
///   7. 참조 자동 연결 (snapTarget, haloRenderer, painting, sceneryReveal)
///
/// 사용자가 직접 해야 할 일:
///   - SceneryRevealSequence.sceneryObjects[] 배열에 풍경 오브젝트 드래그
///   - PaintingSnapTarget 위치/회전을 창문 안쪽에 맞춰 미세 조정
///   - PaintingFrame_Summer 위치를 창문 정면 공중으로 조정
///   - (있다면) ScenarioManager Phase 9 onEnter에 StartScene() 연결
/// </summary>
public static class BorrowedScenerySetup
{
    const string PaintingTexturePath = "Assets/09.Assets/Image/그림액자_여름.jpg";
    const string MaterialFolder = "Assets/04.Materials";
    const string PaintingMaterialPath = MaterialFolder + "/Mat_PaintingFrame_Summer.mat";
    const string HaloMaterialPath = MaterialFolder + "/Mat_PaintingHalo.mat";

    const string PaintingGOName = "PaintingFrame_Summer";
    const string HaloGOName = "Halo";
    const string SnapTargetGOName = "PaintingSnapTarget";
    const string ManagerGOName = "BorrowedSceneryManager";

    [MenuItem("Tools/Borrowed Scenery/Setup Scene Objects")]
    public static void SetupSceneObjects()
    {
        // 1. 머티리얼 보장
        var paintingMat = EnsurePaintingMaterial();
        var haloMat = EnsureHaloMaterial();
        if (paintingMat == null)
        {
            Debug.LogError($"[BorrowedScenerySetup] 그림 머티리얼 생성 실패. {PaintingTexturePath} 확인 필요.");
            return;
        }

        // 2. 카메라 기준 시작 위치 추정
        var cam = Camera.main;
        Vector3 paintingPos, paintingForward;
        if (cam != null)
        {
            paintingPos = cam.transform.position + cam.transform.forward * 0.8f;
            paintingForward = -cam.transform.forward;
        }
        else
        {
            paintingPos = new Vector3(0f, 1.5f, 0.8f);
            paintingForward = Vector3.back;
        }

        // 3. PaintingFrame_Summer GO
        var paintingGO = FindOrCreate(PaintingGOName, () =>
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = PaintingGOName;
            Undo.RegisterCreatedObjectUndo(go, "Create PaintingFrame_Summer");
            return go;
        });
        paintingGO.transform.position = paintingPos;
        paintingGO.transform.rotation = Quaternion.LookRotation(paintingForward, Vector3.up);
        // jpg aspect 1.097:1 + 적당한 multiplier (사용자가 미세 조정)
        const float paintingScale = 0.6f;
        paintingGO.transform.localScale = new Vector3(1.097f * paintingScale, 1.0f * paintingScale, 0.01f);

        // Quad의 MeshCollider 제거 → BoxCollider로 교체
        var existingMeshCol = paintingGO.GetComponent<MeshCollider>();
        if (existingMeshCol != null) Undo.DestroyObjectImmediate(existingMeshCol);

        var box = paintingGO.GetComponent<BoxCollider>();
        if (box == null) box = Undo.AddComponent<BoxCollider>(paintingGO);
        box.size = new Vector3(1f, 1f, 5f); // localScale.z=0.01이라 월드 z=0.05

        var rb = paintingGO.GetComponent<Rigidbody>();
        if (rb == null) rb = Undo.AddComponent<Rigidbody>(paintingGO);
        rb.useGravity = false;
        rb.isKinematic = true;

        var renderer = paintingGO.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            Undo.RecordObject(renderer, "Assign Painting Material");
            renderer.sharedMaterial = paintingMat;
        }

        var paintingFrame = paintingGO.GetComponent<PaintingFrame>();
        if (paintingFrame == null) paintingFrame = Undo.AddComponent<PaintingFrame>(paintingGO);

        // 4. Halo 자식 (haloMat 있을 때만)
        Renderer haloRenderer = null;
        if (haloMat != null)
        {
            var haloGO = FindChild(paintingGO, HaloGOName);
            if (haloGO == null)
            {
                haloGO = GameObject.CreatePrimitive(PrimitiveType.Quad);
                haloGO.name = HaloGOName;
                Undo.RegisterCreatedObjectUndo(haloGO, "Create Halo");
                haloGO.transform.SetParent(paintingGO.transform, false);
            }
            // 그림보다 살짝 큰 후광. local 기준
            haloGO.transform.localPosition = new Vector3(0f, 0f, 0.001f);
            haloGO.transform.localRotation = Quaternion.identity;
            haloGO.transform.localScale = new Vector3(1.1f, 1.1f, 1f);

            var haloMeshCol = haloGO.GetComponent<MeshCollider>();
            if (haloMeshCol != null) Undo.DestroyObjectImmediate(haloMeshCol);

            haloRenderer = haloGO.GetComponent<MeshRenderer>();
            if (haloRenderer != null)
            {
                Undo.RecordObject(haloRenderer, "Assign Halo Material");
                haloRenderer.sharedMaterial = haloMat;
            }
        }

        // 5. PaintingSnapTarget
        var snapTargetGO = FindOrCreate(SnapTargetGOName, () =>
        {
            var go = new GameObject(SnapTargetGOName);
            Undo.RegisterCreatedObjectUndo(go, "Create PaintingSnapTarget");
            return go;
        });
        // 카메라가 있으면 카메라 앞 약간 더 멀리 (창문 위치 추정), 회전은 그림과 동일하게
        if (cam != null)
        {
            snapTargetGO.transform.position = cam.transform.position + cam.transform.forward * 1.5f;
        }
        else
        {
            snapTargetGO.transform.position = new Vector3(0f, 1.5f, 1.5f);
        }
        snapTargetGO.transform.rotation = Quaternion.LookRotation(paintingForward, Vector3.up);

        // 6. BorrowedSceneryManager
        var managerGO = FindOrCreate(ManagerGOName, () =>
        {
            var go = new GameObject(ManagerGOName);
            Undo.RegisterCreatedObjectUndo(go, "Create BorrowedSceneryManager");
            return go;
        });
        var controller = managerGO.GetComponent<BorrowedSceneryController>();
        if (controller == null) controller = Undo.AddComponent<BorrowedSceneryController>(managerGO);
        var sequence = managerGO.GetComponent<SceneryRevealSequence>();
        if (sequence == null) sequence = Undo.AddComponent<SceneryRevealSequence>(managerGO);

        // 7. 참조 자동 연결
        Undo.RecordObject(paintingFrame, "Wire PaintingFrame");
        paintingFrame.snapTarget = snapTargetGO.transform;
        paintingFrame.haloRenderer = haloRenderer;
        if (cam != null) paintingFrame.targetCamera = cam;

        Undo.RecordObject(controller, "Wire BorrowedSceneryController");
        controller.painting = paintingFrame;
        controller.sceneryReveal = sequence;

        // Dirty 표시 — 씬 저장 시 반영
        EditorSceneManager.MarkSceneDirty(paintingGO.scene);

        Selection.activeGameObject = managerGO;

        Debug.Log("[BorrowedScenerySetup] 셋업 완료.\n" +
                  "수동 단계:\n" +
                  "  1. PaintingSnapTarget 위치/회전을 창문 안쪽 한가운데로 미세 조정 (forward = 카메라 방향)\n" +
                  "  2. PaintingFrame_Summer 위치/크기를 창문과 SnapTarget 비율에 맞게 조정\n" +
                  "  3. " + ManagerGOName + " > SceneryRevealSequence.sceneryObjects[] 에 풍경 오브젝트 드래그\n" +
                  "     (plane_sky, plane_mountain, plane_tree는 절대 넣지 말 것)\n" +
                  "  4. (선택) 빛 파티클 프리팹을 만들어 SceneryRevealSequence.lightParticlePrefab에 할당\n" +
                  "  5. (있다면) ScenarioManager.phases[9].onEnter에 BorrowedSceneryController.StartScene() 연결\n" +
                  "  6. " + ManagerGOName + " 인스펙터 우클릭 > 'Start Scene' 으로 단독 테스트");
    }

    [MenuItem("Tools/Borrowed Scenery/Configure Leap Motion (Desktop Mode)")]
    public static void ConfigureLeapMotionDesktop()
    {
        var providers = Object.FindObjectsOfType<LeapXRServiceProvider>(true);
        if (providers.Length == 0)
        {
            Debug.LogError("[BorrowedScenerySetup] 씬에 LeapXRServiceProvider가 없습니다. 먼저 'Setup Leap Motion in Scene' 실행하세요.");
            return;
        }

        var cam = Camera.main;
        if (cam == null)
        {
            var allCams = Object.FindObjectsOfType<Camera>();
            foreach (var c in allCams)
            {
                if (c.gameObject.activeInHierarchy && c.enabled) { cam = c; break; }
            }
            if (cam == null && allCams.Length > 0) cam = allCams[0];
        }

        foreach (var provider in providers)
            ConfigureLeapXRProviderDesktop(provider.gameObject, cam);

        EditorSceneManager.MarkSceneDirty(providers[0].gameObject.scene);
        Debug.Log($"[BorrowedScenerySetup] {providers.Length}개의 LeapXRServiceProvider를 데스크탑 모드로 설정했습니다.\n" +
                  "  - Tracking Optimization: Desktop\n" +
                  "  - Device Offset Mode: ManualHeadOffset\n" +
                  "  - Y/Z/Tilt: 0 / -0.12 / 0\n" +
                  "  - Main Camera: " + (cam != null ? cam.name : "(없음)"));
    }

    [MenuItem("Tools/Borrowed Scenery/Setup Leap Motion in Scene")]
    public static void SetupLeapMotion()
    {
        const string leapManagerPath = "Packages/com.ultraleap.tracking/Core/Runtime/Prefabs/XR Leap Provider Manager.prefab";
        const string capsuleHandsPath = "Packages/com.ultraleap.tracking/Core/Runtime/Prefabs/Hands/Capsule Hands.prefab";

        var leapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(leapManagerPath);
        if (leapPrefab == null)
        {
            Debug.LogError("[BorrowedScenerySetup] XR Leap Provider Manager prefab을 찾을 수 없습니다. Ultraleap Tracking 패키지 설치 확인 필요.");
            return;
        }

        // 활성 카메라 찾기 (Camera.main이 비활성일 수도 있어 fallback)
        var cam = Camera.main;
        if (cam == null)
        {
            var allCams = Object.FindObjectsOfType<Camera>();
            foreach (var c in allCams)
            {
                if (c.gameObject.activeInHierarchy && c.enabled) { cam = c; break; }
            }
            if (cam == null && allCams.Length > 0) cam = allCams[0];
        }

        if (cam == null)
        {
            Debug.LogError("[BorrowedScenerySetup] 씬에 카메라가 없습니다.");
            return;
        }

        // 이미 LeapProvider가 있으면 재사용
        GameObject leapManagerGO = null;
        var existingProvider = Object.FindObjectOfType<LeapProvider>();
        if (existingProvider != null)
        {
            Transform t = existingProvider.transform;
            while (t.parent != null && t.parent.GetComponent<Camera>() == null) t = t.parent;
            leapManagerGO = t.gameObject;
            Debug.Log("[BorrowedScenerySetup] 기존 LeapProvider 재사용: " + leapManagerGO.name);
        }
        else
        {
            leapManagerGO = (GameObject)PrefabUtility.InstantiatePrefab(leapPrefab);
            Undo.RegisterCreatedObjectUndo(leapManagerGO, "Add XR Leap Provider Manager");
            leapManagerGO.transform.SetParent(cam.transform, false);
            // 데스크탑/HMD 양쪽 호환 — 카메라 원점에 그대로 둬도 prefab 내부에서 알아서 처리
            leapManagerGO.transform.localPosition = Vector3.zero;
            leapManagerGO.transform.localRotation = Quaternion.identity;
        }

        // 손 시각화 (Capsule Hands)
        var capsuleHandsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(capsuleHandsPath);
        if (capsuleHandsPrefab != null)
        {
            bool alreadyHasHands = false;
            foreach (Transform child in leapManagerGO.transform)
            {
                if (child.name.Contains("Capsule Hand")) { alreadyHasHands = true; break; }
            }
            if (!alreadyHasHands)
            {
                var handsInstance = (GameObject)PrefabUtility.InstantiatePrefab(capsuleHandsPrefab);
                Undo.RegisterCreatedObjectUndo(handsInstance, "Add Capsule Hands");
                handsInstance.transform.SetParent(leapManagerGO.transform, false);
            }
        }
        else
        {
            Debug.LogWarning("[BorrowedScenerySetup] Capsule Hands prefab 없음 — 손 시각화 생략. 손 잡기는 동작하지만 시각 피드백 없음.");
        }

        // PaintingFrame, BorrowedSceneryController의 leapProvider 참조 자동 연결
        var provider = leapManagerGO.GetComponent<LeapProvider>();
        if (provider == null) provider = leapManagerGO.GetComponentInChildren<LeapProvider>(true);

        if (provider != null)
        {
            var painting = Object.FindObjectOfType<PaintingFrame>();
            if (painting != null)
            {
                Undo.RecordObject(painting, "Wire LeapProvider");
                painting.leapProvider = provider;
                painting.targetCamera = cam;
            }
        }

        // 데스크탑 모드로 자동 설정 (가장 일반적인 셋업)
        ConfigureLeapXRProviderDesktop(leapManagerGO, cam);

        EditorSceneManager.MarkSceneDirty(leapManagerGO.scene);
        Selection.activeGameObject = leapManagerGO;

        Debug.Log("[BorrowedScenerySetup] Leap Motion 셋업 완료 (Desktop Mode).\n" +
                  "  - 카메라 자식으로 'XR Leap Provider Manager' 추가\n" +
                  "  - 'Capsule Hands' 시각화 추가\n" +
                  "  - PaintingFrame.leapProvider 자동 연결\n" +
                  "  - LeapXRServiceProvider: Desktop 모드, MainCamera 자동 연결\n" +
                  "HMD 환경으로 바꾸려면 Inspector에서 Tracking Optimization을 HMD로 변경.");
    }

    static void ConfigureLeapXRProviderDesktop(GameObject leapManagerGO, Camera cam)
    {
        var providers = leapManagerGO.GetComponentsInChildren<LeapXRServiceProvider>(true);
        foreach (var provider in providers)
        {
            Undo.RecordObject(provider, "Configure Leap Desktop Mode");
            var so = new SerializedObject(provider);

            var mainCamProp = so.FindProperty("_mainCamera");
            if (mainCamProp != null && cam != null) mainCamProp.objectReferenceValue = cam;

            // _trackingOptimization = Desktop (enum index 0)
            var trackingProp = so.FindProperty("_trackingOptimization");
            if (trackingProp != null) trackingProp.enumValueIndex = 0;

            // _deviceOffsetMode = ManualHeadOffset (enum index 1)
            var offsetModeProp = so.FindProperty("_deviceOffsetMode");
            if (offsetModeProp != null) offsetModeProp.enumValueIndex = 1;

            var offsetY = so.FindProperty("_deviceOffsetYAxis");
            if (offsetY != null) offsetY.floatValue = 0f;
            var offsetZ = so.FindProperty("_deviceOffsetZAxis");
            if (offsetZ != null) offsetZ.floatValue = -0.12f;
            var tilt = so.FindProperty("_deviceTiltXAxis");
            if (tilt != null) tilt.floatValue = 0f;

            so.ApplyModifiedProperties();
        }
    }

    [MenuItem("Tools/Borrowed Scenery/Configure For Big-Scale Scene")]
    public static void ConfigureForBigScaleScene()
    {
        var painting = GameObject.Find("PaintingFrame_Summer");
        var snap = GameObject.Find("PaintingSnapTarget");
        if (painting == null || snap == null)
        {
            Debug.LogError("[BorrowedScenerySetup] PaintingFrame_Summer 또는 PaintingSnapTarget이 씬에 없습니다.");
            return;
        }

        var pf = painting.GetComponent<PaintingFrame>();
        if (pf == null)
        {
            Debug.LogError("[BorrowedScenerySetup] PaintingFrame 컴포넌트 없음.");
            return;
        }

        // 활성 카메라 찾기
        Camera cam = Camera.main;
        if (cam == null)
        {
            var allCams = Object.FindObjectsOfType<Camera>();
            foreach (var c in allCams)
                if (c.gameObject.activeInHierarchy && c.enabled) { cam = c; break; }
            if (cam == null && allCams.Length > 0) cam = allCams[0];
        }
        if (cam == null)
        {
            Debug.LogError("[BorrowedScenerySetup] 활성 카메라 없음.");
            return;
        }

        Undo.RecordObject(pf, "Configure PaintingFrame for big-scale");
        pf.targetCamera = cam;
        pf.useCameraSpaceGrab = true;
        pf.cameraSpaceGrabReach = 0.4f;
        pf.cameraSpaceGrabRadius = 0.25f;

        // 그림-SnapTarget 거리로 handPositionScale 추정 (손 30cm 이동 = 그림 dist 이동)
        float dist = Vector3.Distance(painting.transform.position, snap.transform.position);
        pf.handPositionScale = Mathf.Max(dist / 0.3f, 1f);

        // snap 임계값도 큰 단위에 맞춰 늘림
        pf.snapDistance = Mathf.Max(dist * 0.15f, 0.3f);

        // SnapTarget 회전을 카메라 방향에 맞춤 (forward = 카메라 향함)
        Undo.RecordObject(snap.transform, "Fix SnapTarget rotation");
        Vector3 toCam = (cam.transform.position - snap.transform.position).normalized;
        if (toCam.sqrMagnitude > 0.0001f)
            snap.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(painting.scene);

        Debug.Log("[BorrowedScenerySetup] 큰 스케일 씬 셋업 완료:\n" +
                  $"  Painting↔SnapTarget: {dist:F2}m\n" +
                  $"  handPositionScale: {pf.handPositionScale:F2}\n" +
                  $"  snapDistance: {pf.snapDistance:F2}m\n" +
                  $"  useCameraSpaceGrab: true\n" +
                  $"  SnapTarget forward → {cam.name}");
    }

    [MenuItem("Tools/Borrowed Scenery/Open Plan File")]
    public static void OpenPlanFile()
    {
        var path = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            ".claude", "plans", "custom-crispy-mochi.md");
        if (System.IO.File.Exists(path))
            System.Diagnostics.Process.Start(path);
        else
            Debug.LogWarning("[BorrowedScenerySetup] Plan 파일 없음: " + path);
    }

    // ──────────────────────────────────────────
    // 머티리얼 보장
    // ──────────────────────────────────────────

    static Material EnsurePaintingMaterial()
    {
        EnsureFolder(MaterialFolder);
        var existing = AssetDatabase.LoadAssetAtPath<Material>(PaintingMaterialPath);
        if (existing != null) return existing;

        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PaintingTexturePath);
        if (texture == null)
        {
            Debug.LogError($"[BorrowedScenerySetup] 텍스처 없음: {PaintingTexturePath}");
            return null;
        }

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            Debug.LogError("[BorrowedScenerySetup] URP/Unlit 셰이더 없음. URP 패키지 확인 필요.");
            return null;
        }
        var mat = new Material(shader);
        ConfigureTransparentMaterial(mat);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", texture);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 1f));

        AssetDatabase.CreateAsset(mat, PaintingMaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static Material EnsureHaloMaterial()
    {
        EnsureFolder(MaterialFolder);
        var existing = AssetDatabase.LoadAssetAtPath<Material>(HaloMaterialPath);
        if (existing != null) return existing;

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;

        var mat = new Material(shader);
        ConfigureTransparentMaterial(mat);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.95f, 0.85f, 0f));

        AssetDatabase.CreateAsset(mat, HaloMaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static void ConfigureTransparentMaterial(Material mat)
    {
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
    }

    // ──────────────────────────────────────────
    // 유틸
    // ──────────────────────────────────────────

    static GameObject FindOrCreate(string name, System.Func<GameObject> factory)
    {
        var existing = GameObject.Find(name);
        if (existing != null) return existing;
        return factory();
    }

    static GameObject FindChild(GameObject parent, string name)
    {
        var t = parent.transform.Find(name);
        return t != null ? t.gameObject : null;
    }

    static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath)) return;
        var parent = System.IO.Path.GetDirectoryName(assetPath).Replace('\\', '/');
        var leaf = System.IO.Path.GetFileName(assetPath);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
