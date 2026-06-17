using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 오카미 방식 먹 그리기 (Unity 6 / URP).
    /// - 립모션 손(또는 마우스)을 따라 입력 위치(uv) → 그 자리에 붓 스탬프를 InkRT에 '덧칠'(누적).
    ///   누적은 CommandBuffer.DrawMesh로 직접 → URP 카메라 클리어에 의존 안 함(확실히 누적).
    /// - 보이는 3D 붓(brushBody)은 brushObjectCamera로 BrushRT에 렌더 → 먹 위에 오버레이로 보임.
    /// - 핀치 = 펜다운. 끝나면 InkRT → PNG 저장. R = 지우기.
    /// 잉크 룩 = 진짜 오카미 brushTexture (Hanok/InkStamp 머티리얼).
    /// </summary>
    [DisallowMultipleComponent]
    public class OkamiBrushDrawer : MonoBehaviour
    {
        public enum InputMode { Auto, Mouse, Leap }

        [Header("Ink (누적)")]
        public int rtSize = 1024;
        public RawImage display;                 // InkRT를 보여줄 RawImage (표지)
        [Tooltip("붓 스탬프 머티리얼 (Hanok/InkStamp + 오카미 brushTexture). 비우면 생성.")]
        public Material imprintMaterial;
        public Texture2D brushTexture;           // imprintMaterial 없을 때 사용
        [Tooltip("붓 두께 (InkRT 0~1 공간). 0.12 정도.")]
        [Range(0.02f, 0.6f)] public float brushScale = 0.13f;
        [Tooltip("스탬프 간격(두께 대비). 작을수록 촘촘/매끈.")]
        [Range(0.02f, 1f)] public float spacing = 0.1f;
        public Color inkColor = new Color(0.04f, 0.03f, 0.05f, 1f);

        [Header("Visible Brush (오버레이)")]
        public Transform brushBody;
        public UnityEngine.Camera brushObjectCamera;
        public RawImage brushDisplay;            // BrushRT 오버레이 (InkLayer 위)
        public int brushRtSize = 1024;
        public float brushViewDepth = 1.2f;
        public Vector3 brushEuler = new Vector3(55f, 180f, 0f);
        public float brushDip = 0.06f;

        [Header("Input")]
        public InputMode mode = InputMode.Auto;
        public LeapProvider leapProvider;
        public HandSmoother handSmoother;
        [Range(0f, 1f)] public float pinchPress = 0.8f;
        [Range(0f, 1f)] public float pinchRelease = 0.55f;
        public Vector2 handXRange = new Vector2(-0.18f, 0.18f);
        public Vector2 handYRange = new Vector2(0.08f, 0.40f);
        [Tooltip("입력 y를 뒤집어야 하면 ON (위아래 반대로 그려질 때).")]
        public bool flipY = false;

        [Header("Completion / Save")]
        public float idleFinishSeconds = 3f;
        public KeyCode finishKey = KeyCode.Return;
        public KeyCode clearKey = KeyCode.R;
        public bool saveOnFinish = true;
        public string subFolder = "signatures";

        public bool IsFinished { get; private set; }

        RenderTexture _inkRT, _brushRT;
        Mesh _quad;
        CommandBuffer _cb;
        Matrix4x4 _proj;
        bool _pinchLatched, _hasLast, _started;
        Vector2 _lastUv;
        float _idleTimer;

        void Awake()
        {
            if (handSmoother == null) handSmoother = HandSmoother.GetOrCreate();
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();

            _inkRT = new RenderTexture(rtSize, rtSize, 0, RenderTextureFormat.ARGB32) { wrapMode = TextureWrapMode.Clamp };
            _inkRT.Create();
            ClearRT(_inkRT);

            if (imprintMaterial == null)
            {
                var sh = Shader.Find("Hanok/InkStamp");
                if (sh != null) { imprintMaterial = new Material(sh); if (brushTexture != null) imprintMaterial.SetTexture("_MainTex", brushTexture); imprintMaterial.SetColor("_InkColor", inkColor); }
            }

            _quad = BuildQuad();
            _cb = new CommandBuffer { name = "InkStamp" };
            _proj = Matrix4x4.Ortho(0f, 1f, 0f, 1f, -10f, 10f);

            if (display != null) { display.texture = _inkRT; display.color = Color.white; }

            if (brushObjectCamera != null)
            {
                _brushRT = new RenderTexture(brushRtSize, brushRtSize, 24, RenderTextureFormat.ARGB32) { wrapMode = TextureWrapMode.Clamp };
                _brushRT.Create();
                brushObjectCamera.targetTexture = _brushRT;
                brushObjectCamera.clearFlags = CameraClearFlags.SolidColor;
                brushObjectCamera.backgroundColor = new Color(0, 0, 0, 0);
                if (brushDisplay != null) { brushDisplay.texture = _brushRT; brushDisplay.color = Color.white; }
            }
        }

        void OnDestroy()
        {
            if (_inkRT != null) { _inkRT.Release(); Destroy(_inkRT); }
            if (_brushRT != null) { _brushRT.Release(); Destroy(_brushRT); }
            if (_cb != null) _cb.Release();
            if (_quad != null) Destroy(_quad);
        }

        void Update()
        {
            if (Input.GetKeyDown(clearKey)) { ClearAll(); return; }
            if (GuideInputGate.IsLocked)
            {
                _hasLast = false;
                return;
            }
            if (IsFinished) return;

            bool got = TryGetInput(out Vector2 uv, out bool penDown);
            if (flipY) uv.y = 1f - uv.y;

            if (got && brushBody != null && brushObjectCamera != null)
            {
                Vector3 wp = brushObjectCamera.ViewportToWorldPoint(new Vector3(uv.x, uv.y, brushViewDepth));
                if (penDown) wp -= brushObjectCamera.transform.up * brushDip;
                brushBody.position = wp;
                brushBody.rotation = brushObjectCamera.transform.rotation * Quaternion.Euler(brushEuler);
            }

            if (got && penDown && imprintMaterial != null)
            {
                if (!_hasLast) StampPath(uv, uv);
                else StampPath(_lastUv, uv);
                _lastUv = uv; _hasLast = true;
                _started = true; _idleTimer = 0f;
            }
            else _hasLast = false;

            if (_started && !penDown && idleFinishSeconds > 0f)
            {
                _idleTimer += Time.deltaTime;
                if (_idleTimer >= idleFinishSeconds) Finish();
            }
            if (Input.GetKeyDown(finishKey)) Finish();
        }

        void StampPath(Vector2 a, Vector2 b)
        {
            _cb.Clear();
            _cb.SetRenderTarget(_inkRT);
            _cb.SetViewProjectionMatrices(Matrix4x4.identity, _proj);
            float dist = Vector2.Distance(a, b);
            float step = Mathf.Max(0.002f, brushScale * spacing);
            int n = Mathf.Clamp(Mathf.CeilToInt(dist / step), 1, 512);
            for (int k = 1; k <= n; k++)
            {
                Vector2 p = Vector2.Lerp(a, b, k / (float)n);
                var m = Matrix4x4.TRS(new Vector3(p.x, p.y, 0f), Quaternion.identity, new Vector3(brushScale, brushScale, 1f));
                _cb.DrawMesh(_quad, m, imprintMaterial, 0, 0);
            }
            Graphics.ExecuteCommandBuffer(_cb);
        }

        static Mesh BuildQuad()
        {
            var m = new Mesh();
            m.vertices = new Vector3[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            m.uv = new Vector2[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            return m;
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
                SmoothedHand h = handSmoother != null ? handSmoother.SmoothCached(raw) : default;
                if (!h.IsValid) continue;
                float score = h.PinchStrength + h.Confidence * 0.25f;
                if (score > bestScore) { bestScore = score; best = h; }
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

        public void ClearAll()
        {
            ClearRT(_inkRT);
            IsFinished = false; _started = false; _hasLast = false; _idleTimer = 0f;
            if (display != null) display.texture = _inkRT;
        }

        static void ClearRT(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, new Color(0, 0, 0, 0));
            RenderTexture.active = prev;
        }

        [ContextMenu("Finish")]
        public void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            if (saveOnFinish) SaveToPng();
        }

        public string SaveToPng()
        {
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, subFolder);
                Directory.CreateDirectory(dir);
                int index = Directory.GetFiles(dir, "sig_*.png").Length + 1;
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string full = Path.Combine(dir, $"sig_{index:D4}_{stamp}.png");
                var prev = RenderTexture.active;
                RenderTexture.active = _inkRT;
                var shot = new Texture2D(_inkRT.width, _inkRT.height, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(0, 0, _inkRT.width, _inkRT.height), 0, 0);
                shot.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(full, shot.EncodeToPNG());
                Destroy(shot);
                string log = Path.Combine(dir, "signatures_log.csv");
                bool header = !File.Exists(log);
                using (var sw = new StreamWriter(log, true)) { if (header) sw.WriteLine("index,timestamp,file"); sw.WriteLine($"{index},{stamp},{Path.GetFileName(full)}"); }
                Debug.Log($"[OkamiBrushDrawer] 사인 저장: {full}");
                return full;
            }
            catch (Exception e) { Debug.LogError($"[OkamiBrushDrawer] 저장 실패: {e.Message}"); return null; }
        }
    }
}
