using System.Collections.Generic;
using UnityEngine;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 오카미 붓 리그(BrushRig)를 립모션으로 구동 + 둥근 먹 텍스처를 경로 따라 '찍어'(dab) 그림.
    /// - LineRenderer 대신 점(둥근 붓팁) 스탬프 → 텍스처 살아있고, 밀림/반원 없음.
    /// - 붓 이동 + Animator X/Y/isDrawing(휨) + New Sprite 점.
    /// 각 획은 dab 쿼드들을 누적한 메쉬 1개(효율적). R = 지우기.
    /// </summary>
    [DisallowMultipleComponent]
    public class OkamiPenController : MonoBehaviour
    {
        public enum InputMode { Auto, Mouse, Leap }

        [Header("Brush Rig")]
        public Transform brushRoot;
        public Animator brushAnimator;
        public Transform dot;
        public UnityEngine.Camera viewCamera;

        [Header("Placement")]
        public float planeDepth = 1.05f;
        public Vector3 brushTipOffset = new Vector3(0f, 0.02f, 0f);
        public float hover = 0.02f;

        [Header("Dab Stroke (점 찍기)")]
        [Tooltip("둥근 먹 텍스처 머티리얼 (Hanok/InkStamp + 오카미 brushTexture). 비우면 생성.")]
        public Material dabMaterial;
        public Texture2D dabTexture;
        [Tooltip("점(붓팁) 지름(월드).")]
        public float dabSize = 0.18f;
        [Tooltip("점 간격(지름 대비). 작을수록 촘촘/매끈.")]
        [Range(0.05f, 1f)] public float dabSpacing = 0.25f;
        public Color inkColor = new Color(0.04f, 0.03f, 0.05f, 1f);

        [Header("Bend Anim")]
        public float velScale = 45f;
        [Range(0.01f, 1f)] public float animLerp = 0.3f;

        [Header("Input")]
        public InputMode mode = InputMode.Auto;
        public LeapProvider leapProvider;
        public HandSmoother handSmoother;
        [Range(0f, 1f)] public float pinchPress = 0.8f;
        [Range(0f, 1f)] public float pinchRelease = 0.55f;
        public Vector2 handXRange = new Vector2(-0.18f, 0.18f);
        public Vector2 handYRange = new Vector2(0.08f, 0.40f);
        public bool flipY = false;

        [Header("Reset")]
        public KeyCode clearKey = KeyCode.R;

        readonly List<GameObject> _strokes = new List<GameObject>();
        Mesh _mesh; List<Vector3> _v; List<Vector2> _uv; List<int> _tri; bool _dirty;
        Vector3 _lastDab; bool _hasDab;
        bool _downLast, _pinchLatched, _hasUv;
        Vector2 _lastUv;
        float _ax, _ay;

        void Awake()
        {
            if (viewCamera == null) viewCamera = UnityEngine.Camera.main;
            if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            if (brushRoot != null)
            {
                if (brushAnimator == null) brushAnimator = brushRoot.GetComponentInChildren<Animator>(true);
                if (dot == null) { var t = brushRoot.Find("New Sprite"); if (t != null) dot = t; }
            }
            if (dabMaterial == null)
            {
                var sh = Shader.Find("Hanok/InkStamp");
                if (sh != null) { dabMaterial = new Material(sh); if (dabTexture != null) dabMaterial.SetTexture("_MainTex", dabTexture); dabMaterial.SetColor("_InkColor", inkColor); }
            }
        }

        void LateUpdate()
        {
            if (_dirty && _mesh != null)
            {
                _mesh.SetVertices(_v); _mesh.SetUVs(0, _uv); _mesh.SetTriangles(_tri, 0); _mesh.RecalculateBounds();
                _dirty = false;
            }
        }

        void Update()
        {
            if (Input.GetKeyDown(clearKey)) ClearAll();
            if (GuideInputGate.IsLocked)
            {
                _downLast = false;
                _hasDab = false;
                _hasUv = false;
                if (brushAnimator != null) brushAnimator.SetBool("isDrawing", false);
                return;
            }

            if (!TryGetInput(out Vector2 uv, out bool penDown)) return;
            if (flipY) uv.y = 1f - uv.y;
            if (viewCamera == null) return;

            Vector3 draw = viewCamera.ViewportToWorldPoint(new Vector3(uv.x, uv.y, planeDepth));

            // 붓 이동
            if (brushRoot != null)
            {
                Vector3 up = viewCamera.transform.up;
                brushRoot.position = draw + brushTipOffset + up * (penDown ? 0f : hover);
            }
            if (dot != null) dot.position = draw;

            // 휨 애니메이션
            float vx = 0f, vy = 0f;
            if (_hasUv) { vx = (uv.x - _lastUv.x) * velScale; vy = (uv.y - _lastUv.y) * velScale; }
            _ax = Mathf.Lerp(_ax, Mathf.Clamp(vx, -1f, 1f), animLerp);
            _ay = Mathf.Lerp(_ay, Mathf.Clamp(vy, -1f, 1f), animLerp);
            if (brushAnimator != null)
            {
                brushAnimator.SetFloat("X", _ax);
                brushAnimator.SetFloat("Y", _ay);
                brushAnimator.SetBool("isDrawing", penDown);
            }
            _lastUv = uv; _hasUv = true;

            // 점 찍기
            if (penDown && dabMaterial != null)
            {
                if (!_downLast) { StartStroke(); AddDab(draw); _lastDab = draw; _hasDab = true; }
                else if (_hasDab)
                {
                    float dist = Vector3.Distance(draw, _lastDab);
                    float step = Mathf.Max(0.0005f, dabSize * dabSpacing);
                    int n = Mathf.Clamp(Mathf.CeilToInt(dist / step), 1, 256);
                    for (int k = 1; k <= n; k++) AddDab(Vector3.Lerp(_lastDab, draw, k / (float)n));
                    _lastDab = draw;
                }
                _dirty = true;
            }
            else { _hasDab = false; }
            _downLast = penDown;
        }

        void StartStroke()
        {
            var go = new GameObject("InkStroke");
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = dabMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _mesh = new Mesh { name = "InkStrokeMesh" };
            mf.sharedMesh = _mesh;
            _v = new List<Vector3>(); _uv = new List<Vector2>(); _tri = new List<int>();
            _strokes.Add(go);
        }

        void AddDab(Vector3 center)
        {
            if (_v == null || viewCamera == null) return;
            float h = dabSize * 0.5f;
            Vector3 r = viewCamera.transform.right * h;
            Vector3 u = viewCamera.transform.up * h;
            int b = _v.Count;
            _v.Add(center - r - u); _v.Add(center + r - u); _v.Add(center + r + u); _v.Add(center - r + u);
            _uv.Add(new Vector2(0, 0)); _uv.Add(new Vector2(1, 0)); _uv.Add(new Vector2(1, 1)); _uv.Add(new Vector2(0, 1));
            _tri.Add(b); _tri.Add(b + 2); _tri.Add(b + 1);
            _tri.Add(b); _tri.Add(b + 3); _tri.Add(b + 2);
        }

        public void ClearAll()
        {
            foreach (var g in _strokes) if (g != null) Destroy(g);
            _strokes.Clear();
            _mesh = null; _v = null; _uv = null; _tri = null; _hasDab = false;
        }

        bool TryGetInput(out Vector2 uv, out bool penDown)
        {
            uv = default; penDown = false;
            bool useLeap = mode == InputMode.Leap || (mode == InputMode.Auto && HasLeapHand());
            if (useLeap && TryLeap(out uv, out penDown)) return true;
            if (mode != InputMode.Leap)
            {
                Vector2 mp = Input.mousePosition;
                uv = new Vector2(mp.x / Screen.width, mp.y / Screen.height);
                penDown = Input.GetMouseButton(0);
                return true;
            }
            return false;
        }

        bool HasLeapHand()
        {
            if (GuideInputGate.IsLocked) return false;
            if (leapProvider == null) return false;
            var f = leapProvider.CurrentFrame;
            return f != null && f.Hands != null && f.Hands.Count > 0;
        }

        bool TryLeap(out Vector2 uv, out bool penDown)
        {
            uv = default; penDown = false;
            if (GuideInputGate.IsLocked) return false;
            if (leapProvider == null) return false;
            var frame = leapProvider.CurrentFrame;
            if (frame == null || frame.Hands == null || frame.Hands.Count == 0) return false;
            SmoothedHand best = default; float bestScore = -1f;
            foreach (Hand raw in frame.Hands)
            {
                SmoothedHand hnd = handSmoother != null ? handSmoother.SmoothCached(raw) : default;
                if (!hnd.IsValid) continue;
                float score = hnd.PinchStrength + hnd.Confidence * 0.25f;
                if (score > bestScore) { bestScore = score; best = hnd; }
            }
            if (!best.IsValid) return false;
            if (best.PinchStrength >= pinchPress) _pinchLatched = true;
            else if (best.PinchStrength <= pinchRelease) _pinchLatched = false;
            penDown = _pinchLatched;
            Vector3 tip = (best.ThumbTipPosition + best.IndexTipPosition) * 0.5f;
            uv = new Vector2(
                Mathf.Clamp01(Mathf.InverseLerp(handXRange.x, handXRange.y, tip.x)),
                Mathf.Clamp01(Mathf.InverseLerp(handYRange.x, handYRange.y, tip.y)));
            return true;
        }
    }
}
