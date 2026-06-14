using System;
using System.IO;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// 평면 종이(책 표지)에 먹선을 긋는 2D 사인 캔버스 — 리본(ribbon) 방식.
    /// 손 경로를 따라 가로형 마른붓 텍스처를 '띠처럼' 입힌다 → 결(섬유)이 획을 따라 흐름.
    /// (도장 방식과 달리 방향이 꺾여도 결이 자연스럽게 따라가고 모서리가 매끈.)
    /// 완료(Finish) 시 InkBleed 셰이더로 번짐 후 PNG 저장. 미장과 완전히 독립.
    /// </summary>
    [DisallowMultipleComponent]
    public class InkSignatureCanvas : MonoBehaviour
    {
        [Serializable] public class StringEvent : UnityEvent<string> { }

        [Header("Canvas Size")]
        public int textureSize = 1024;

        [Header("Display")]
        [Tooltip("사인을 보여줄 RawImage. 그리는 중엔 잉크 텍스처, 완료 후엔 번짐 결과 RT.")]
        public RawImage targetImage;

        [Header("Brush (리본 텍스처)")]
        [Tooltip("획 방향으로 결이 흐르는 가로형 마른붓 스트로크 텍스처(Read/Write). 비우면 절차적 생성.")]
        public Texture2D brushTip;
        [Tooltip("획 두께(px).")]
        [Range(4, 300)] public int brushPixelSize = 58;
        [Tooltip("텍스처가 획 방향으로 반복되는 길이(px). 클수록 결이 길게 늘어남.")]
        public float tileLength = 200f;
        public Color inkColor = new Color(0.04f, 0.03f, 0.05f, 1f);
        [Range(0f, 1f)] public float flow = 1f;

        [Header("Grain (선택 — 0이면 끔, 종이 결)")]
        [Range(0f, 1f)] public float grainAmount = 0f;
        public float grainScale = 65f;

        [Header("Bleed (완료 연출)")]
        public Material bleedMaterial;
        public Texture2D noiseTexture;
        public float bleedDuration = 1.2f;
        public AnimationCurve bleedCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

        [Header("Save")]
        public bool saveOnFinish = true;
        public string subFolder = "signatures";

        [Header("Events")]
        public UnityEvent onFinishStarted;
        public StringEvent onSaved;

        public bool HasInk { get; private set; }
        public bool IsFinished { get; private set; }

        Texture2D _ink;
        Color32[] _pixels;
        float[] _grain;
        float[] _brush;          // 스트로크 텍스처 alpha
        int _brushW, _brushH;
        bool _dirty;
        bool _hasLast;
        Vector2 _lastPt;
        float _cumLen;
        RenderTexture _displayRT;
        Color32 _inkColor32;
        Color32 _clear = new Color32(0, 0, 0, 0);

        void Awake()
        {
            BuildCanvas();
            BuildBrush();
            EnsureBleedSetup();
            ShowDrawingTexture();
        }

        void OnDestroy()
        {
            if (_ink != null) Destroy(_ink);
            if (_displayRT != null) { _displayRT.Release(); Destroy(_displayRT); }
        }

        // ---------- 외부 API ----------

        public void Stroke(Vector2 uv, bool penDown)
        {
            if (IsFinished) return;
            if (!penDown) { _hasLast = false; return; }

            float fx = Mathf.Clamp01(uv.x) * (textureSize - 1);
            float fy = Mathf.Clamp01(uv.y) * (textureSize - 1);
            Vector2 cur = new Vector2(fx, fy);

            if (!_hasLast)
            {
                _lastPt = cur;
                _cumLen = 0f;
                _hasLast = true;
                return;
            }

            Vector2 d = cur - _lastPt;
            float segLen = d.magnitude;
            if (segLen < 1f) return;

            RasterSeg(_lastPt, cur, _cumLen / Mathf.Max(1f, tileLength));
            _cumLen += segLen;
            _lastPt = cur;
            _dirty = true;
            HasInk = true;
        }

        [ContextMenu("Finish")]
        public void Finish()
        {
            if (IsFinished || !isActiveAndEnabled) return;
            IsFinished = true;
            onFinishStarted?.Invoke();
            StartCoroutine(FinishRoutine());
        }

        public void ResetCanvas()
        {
            StopAllCoroutines();
            IsFinished = false;
            HasInk = false;
            _hasLast = false;
            _cumLen = 0f;
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = _clear;
            _ink.SetPixels32(_pixels);
            _ink.Apply(false);
            if (bleedMaterial != null) bleedMaterial.SetFloat("_Bleed", 0f);
            ShowDrawingTexture();
        }

        // ---------- 내부 ----------

        void LateUpdate()
        {
            if (_dirty)
            {
                _ink.SetPixels32(_pixels);
                _ink.Apply(false);
                _dirty = false;
            }
        }

        void BuildCanvas()
        {
            textureSize = Mathf.Clamp(textureSize, 64, 4096);
            _ink = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false, true);
            _ink.wrapMode = TextureWrapMode.Clamp;
            _ink.filterMode = FilterMode.Bilinear;
            _pixels = new Color32[textureSize * textureSize];
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = _clear;
            _ink.SetPixels32(_pixels);
            _ink.Apply(false);
            _inkColor32 = inkColor;
            if (grainAmount > 0f) BuildGrain();
        }

        void BuildGrain()
        {
            _grain = new float[textureSize * textureSize];
            float sc = Mathf.Max(1f, grainScale);
            for (int y = 0; y < textureSize; y++)
                for (int x = 0; x < textureSize; x++)
                {
                    float u = x / (float)textureSize, v = y / (float)textureSize;
                    float g1 = Mathf.PerlinNoise(u * sc, v * sc);
                    float g2 = Mathf.PerlinNoise(u * sc * 2.3f + 5f, v * sc * 2.3f + 5f);
                    _grain[y * textureSize + x] = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(0.6f * g1 + 0.45f * g2));
                }
        }

        void BuildBrush()
        {
            _inkColor32 = inkColor;

            if (brushTip != null && brushTip.isReadable)
            {
                int w = Mathf.Clamp(brushTip.width, 8, 1024);
                int h = Mathf.Clamp(brushTip.height, 8, 512);
                _brushW = w; _brushH = h;
                _brush = new float[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        _brush[y * w + x] = Mathf.Clamp01(brushTip.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h).a);
            }
            else
            {
                // 절차적 가로 마른붓 — 결(lane)은 v에만 의존 → 획 방향(x)으로 매끈하게 타일링.
                int w = 256, h = 96;
                _brushW = w; _brushH = h;
                _brush = new float[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                        float cy = v - 0.5f;
                        float tW = Mathf.Clamp01((Mathf.Abs(cy) / 0.5f - 0.18f) / 0.82f);
                        float fw = Mathf.SmoothStep(1f, 0f, tW);
                        float lane = Mathf.PerlinNoise(7.3f, v * 11f);
                        float laneCut = Mathf.Lerp(1f, 0.12f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((lane - 0.55f) / 0.32f)));
                        float a = fw * laneCut;
                        float ragged = Mathf.PerlinNoise(u * 8f + 3f, v * 8f + 3f);
                        a *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((a - 0.13f * (1f - ragged)) / 0.22f));
                        _brush[y * w + x] = Mathf.Clamp01(a * 1.15f);
                    }
            }
        }

        // u: 획방향(반복), v: 폭방향(0..1). x는 wrap, y는 clamp.
        float SampleStroke(float u, float v)
        {
            u = u - Mathf.Floor(u);
            v = Mathf.Clamp01(v);
            float fx = u * _brushW - 0.5f;
            float fy = v * (_brushH - 1);
            int x0 = Mathf.FloorToInt(fx); float tx = fx - x0;
            int x1 = x0 + 1;
            x0 = ((x0 % _brushW) + _brushW) % _brushW;
            x1 = ((x1 % _brushW) + _brushW) % _brushW;
            int y0 = Mathf.Clamp((int)fy, 0, _brushH - 1);
            int y1 = Mathf.Min(y0 + 1, _brushH - 1);
            float ty = fy - y0;
            float a = Mathf.Lerp(_brush[y0 * _brushW + x0], _brush[y0 * _brushW + x1], tx);
            float b = Mathf.Lerp(_brush[y1 * _brushW + x0], _brush[y1 * _brushW + x1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        void RasterSeg(Vector2 A, Vector2 B, float uStart)
        {
            Vector2 d = B - A;
            float segLen = d.magnitude;
            if (segLen < 0.001f) return;
            Vector2 dir = d / segLen;
            Vector2 nor = new Vector2(-dir.y, dir.x);
            float half = brushPixelSize * 0.5f;
            float cap = half;                          // 조인트(모서리) 메움
            float fa = flow * inkColor.a;

            int ix0 = Mathf.Max(0, (int)(Mathf.Min(A.x, B.x) - half - 1));
            int ix1 = Mathf.Min(textureSize - 1, (int)(Mathf.Max(A.x, B.x) + half + 1));
            int iy0 = Mathf.Max(0, (int)(Mathf.Min(A.y, B.y) - half - 1));
            int iy1 = Mathf.Min(textureSize - 1, (int)(Mathf.Max(A.y, B.y) + half + 1));

            for (int yy = iy0; yy <= iy1; yy++)
            {
                int rb = yy * textureSize;
                for (int xx = ix0; xx <= ix1; xx++)
                {
                    float rx = xx + 0.5f - A.x, ry = yy + 0.5f - A.y;
                    float along = rx * dir.x + ry * dir.y;
                    float across = rx * nor.x + ry * nor.y;
                    if (along < -cap || along > segLen + cap || Mathf.Abs(across) > half) continue;

                    float u = uStart + along / Mathf.Max(1f, tileLength);
                    float v = across / brushPixelSize + 0.5f;
                    float aTex = SampleStroke(u, v) * fa;
                    int idx = rb + xx;
                    if (grainAmount > 0f && _grain != null)
                        aTex *= 1f - grainAmount + grainAmount * _grain[idx];
                    if (aTex <= 0.003f) continue;

                    byte na = (byte)(aTex * 255f);
                    Color32 cur = _pixels[idx];
                    if (na > cur.a)
                    {
                        cur.r = _inkColor32.r; cur.g = _inkColor32.g; cur.b = _inkColor32.b; cur.a = na;
                        _pixels[idx] = cur;
                    }
                }
            }
        }

        void EnsureBleedSetup()
        {
            if (bleedMaterial == null)
            {
                var sh = Shader.Find("Hanok/InkBleed");
                if (sh != null) bleedMaterial = new Material(sh);
            }
            if (noiseTexture == null) noiseTexture = BuildNoise(256);
            if (bleedMaterial != null)
            {
                bleedMaterial.SetTexture("_NoiseTex", noiseTexture);
                bleedMaterial.SetColor("_InkColor", inkColor);
                bleedMaterial.SetFloat("_Bleed", 0f);
            }
            if (_displayRT == null)
            {
                _displayRT = new RenderTexture(textureSize, textureSize, 0, RenderTextureFormat.ARGB32);
                _displayRT.wrapMode = TextureWrapMode.Clamp;
                _displayRT.Create();
            }
        }

        static Texture2D BuildNoise(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.R8, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            var px = new Color32[size * size];
            float scale = 6f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float n = Mathf.PerlinNoise(x / (float)size * scale, y / (float)size * scale);
                    byte b = (byte)(Mathf.Clamp01(n) * 255f);
                    px[y * size + x] = new Color32(b, b, b, 255);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        void ShowDrawingTexture()
        {
            if (targetImage != null)
            {
                targetImage.texture = _ink;
                targetImage.material = null;
                targetImage.color = Color.white;
            }
        }

        IEnumerator FinishRoutine()
        {
            if (_dirty) { _ink.SetPixels32(_pixels); _ink.Apply(false); _dirty = false; }
            EnsureBleedSetup();

            if (targetImage != null) targetImage.texture = _displayRT;

            if (bleedMaterial != null)
            {
                float t = 0f;
                while (t < bleedDuration)
                {
                    t += Time.deltaTime;
                    float u = bleedCurve.Evaluate(Mathf.Clamp01(t / Mathf.Max(0.0001f, bleedDuration)));
                    bleedMaterial.SetFloat("_Bleed", u);
                    Graphics.Blit(_ink, _displayRT, bleedMaterial);
                    yield return null;
                }
                bleedMaterial.SetFloat("_Bleed", 1f);
                Graphics.Blit(_ink, _displayRT, bleedMaterial);
            }

            if (saveOnFinish)
            {
                string path = SaveToPng();
                if (!string.IsNullOrEmpty(path)) onSaved?.Invoke(path);
            }
        }

        public string SaveToPng()
        {
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, subFolder);
                Directory.CreateDirectory(dir);

                int index = Directory.GetFiles(dir, "sig_*.png").Length + 1;
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string file = $"sig_{index:D4}_{stamp}.png";
                string full = Path.Combine(dir, file);

                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = _displayRT;
                var shot = new Texture2D(_displayRT.width, _displayRT.height, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(0, 0, _displayRT.width, _displayRT.height), 0, 0);
                shot.Apply();
                RenderTexture.active = prev;

                byte[] png = shot.EncodeToPNG();
                Destroy(shot);
                File.WriteAllBytes(full, png);

                string log = Path.Combine(dir, "signatures_log.csv");
                bool header = !File.Exists(log);
                using (var sw = new StreamWriter(log, true))
                {
                    if (header) sw.WriteLine("index,timestamp,file");
                    sw.WriteLine($"{index},{stamp},{file}");
                }

                Debug.Log($"[InkSignatureCanvas] 사인 저장: {full}");
                return full;
            }
            catch (Exception e)
            {
                Debug.LogError($"[InkSignatureCanvas] 저장 실패: {e.Message}");
                return null;
            }
        }

        [ContextMenu("Test: Draw Sample Stroke")]
        void TestStroke()
        {
            ResetCanvas();
            int n = 120;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float x = 0.2f + 0.6f * t;
                float y = 0.5f + 0.18f * Mathf.Sin(t * Mathf.PI * 3f);
                Stroke(new Vector2(x, y), true);
            }
            _hasLast = false;
            if (_dirty) { _ink.SetPixels32(_pixels); _ink.Apply(false); _dirty = false; }
        }
    }
}
