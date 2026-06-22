using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;

/// <summary>
/// Phase 0 링 인터랙션 컨트롤러 (DOTween 없이 Coroutine 기반)
/// IntroHandDetectTrigger.Progress(0~1)를 읽어 링 채우기 + 도트 점등 구동.
/// IntroUIController를 대체함.
/// </summary>
public class HandRingController : MonoBehaviour
{
    // ── 참조 ──────────────────────────────────────────────
    [Header("손 인식 트리거")]
    public IntroHandDetectTrigger handTrigger;

    [Header("링 UI")]
    public Image            ringTrack;
    public Image            ringFill;
    public RectTransform[]  dotRects;
    public Image[]          dotImages;

    [Header("화면 요소")]
    public GameObject       idleScreen;    // Image 또는 RawImage(VideoPlayer 출력) 대기 화면
    public GameObject       ringRoot;      // RingRoot — 512×512
    public TextMeshProUGUI  guideText;
    public TextMeshProUGUI  completeText;  // "Complete!" 완료 텍스트
    public Image            fadePanel;     // 전환 페이드 패널

    [Header("메시지")]
    public string scanningMessage = "Scanning...";
    public string completeMessage = "Complete!";

    [Header("도트 색상")]
    public Color dotInactive = new Color(1f, 1f, 1f, 0.20f);
    public Color dotNext     = new Color(1f, 1f, 1f, 0.55f);
    public Color dotActive   = new Color(1f, 1f, 1f, 0.95f);

    [Header("전환 연출")]
    public float idleFadeDuration = 0.5f;   // idle 화면 페이드아웃 시간
    public float scanStartDelay   = 0.3f;   // 페이드 후 링 등장까지 대기

    [Header("완료 연출")]
    public float completePause  = 0.6f;
    public float fadeDuration   = 0.5f;

    // ── 내부 상태 ──────────────────────────────────────────
    private bool _completed     = false;
    private int  _activatedDots = 0;
    private bool _wasScanning   = false;
    private Coroutine _transitionRoutine;
    private float _progressOffset = 0f;   // 전환 완료 시점의 progress (시각 보정용)

    // 도트 i가 각도 i*45°에 있으므로, fillAmount = i/8 일 때 호가 도트에 도달
    float DotThreshold(int i) => i / 8f;

    // ─────────────────────────────────────────────────────
    void Awake()
    {
        InitSprites();
        PlaceDots();

        // 완료 텍스트 투명하게
        if (completeText != null)
            SetAlpha(completeText, 0f);
    }

    void OnEnable()
    {
        SetIdleState();

        if (handTrigger != null)
        {
            handTrigger.onScanStart.AddListener(OnScanStart);
            handTrigger.onScanReset.AddListener(OnScanReset);
            handTrigger.onScanComplete.AddListener(OnScanComplete);
        }
    }

    void OnDisable()
    {
        if (handTrigger != null)
        {
            handTrigger.onScanStart.RemoveListener(OnScanStart);
            handTrigger.onScanReset.RemoveListener(OnScanReset);
            handTrigger.onScanComplete.RemoveListener(OnScanComplete);
        }
    }

    void Update()
    {
        if (_completed || handTrigger == null) return;
        if (!_wasScanning) return;   // idle 상태에서는 업데이트 안함

        float p = handTrigger.Progress;
        // 전환 시간만큼 보정 → 링이 0부터 시작하는 것처럼 보임
        float visualP = (_progressOffset < 1f)
            ? Mathf.Clamp01((p - _progressOffset) / (1f - _progressOffset))
            : 1f;
        ringFill.fillAmount = visualP;
        UpdateDots(visualP);
    }

    // ── 이벤트 콜백 ────────────────────────────────────────
    void OnScanStart()
    {
        if (_completed) return;
        if (_transitionRoutine != null) StopCoroutine(_transitionRoutine);
        _transitionRoutine = StartCoroutine(TransitionToScan());
    }

    void OnScanReset()
    {
        if (_completed) return;
        if (_transitionRoutine != null) { StopCoroutine(_transitionRoutine); _transitionRoutine = null; }
        SetIdleState();
    }

    // ── idle → 스캔 전환 연출 ──────────────────────────────
    IEnumerator TransitionToScan()
    {
        // 1. idle 화면 페이드 아웃
        var idleGraphic = idleScreen != null ? idleScreen.GetComponent<Graphic>() : null;
        if (idleGraphic != null)
            yield return StartCoroutine(FadeGraphic(idleGraphic, 0f, idleFadeDuration));

        StopIdleVideo();
        SetActive(idleScreen, false);

        // 2. 짧은 딜레이 (어두운 배경만 보이는 순간)
        yield return new WaitForSeconds(scanStartDelay);

        // 3. 링 등장 + 스캔 시작 (현재 progress를 오프셋으로 저장 → 0부터 시작)
        _progressOffset = handTrigger != null ? handTrigger.Progress : 0f;
        SetActive(ringRoot, true);
        SetGuide(scanningMessage);
        _wasScanning = true;
        _transitionRoutine = null;
    }

    void OnScanComplete()
    {
        StartCoroutine(CompleteSequence());
    }

    // ── 상태 관리 ──────────────────────────────────────────
    void SetIdleState()
    {
        // idle 이미지 알파 복원 (페이드 도중 리셋될 수 있으므로)
        if (idleScreen != null)
        {
            var graphic = idleScreen.GetComponent<Graphic>();
            if (graphic != null) { var c = graphic.color; c.a = 1f; graphic.color = c; }
        }
        SetActive(idleScreen, true);
        PlayIdleVideo();
        SetActive(ringRoot, false);
        if (ringFill != null) ringFill.fillAmount = 0f;
        ResetDots();
        SetGuide("");
        _activatedDots   = 0;
        _wasScanning     = false;
        _progressOffset  = 0f;
    }

    void SetGuide(string msg)
    {
        if (guideText != null) guideText.text = msg;
    }

    // ── 도트 업데이트 ──────────────────────────────────────
    void UpdateDots(float progress)
    {
        int nowActive = 0;
        for (int i = 0; i < dotImages.Length; i++)
            if (progress >= DotThreshold(i)) nowActive = i + 1;

        // 새로 활성화된 도트
        for (int i = _activatedDots; i < nowActive; i++)
            StartCoroutine(ActivateDot(i));

        // 되돌아간 경우 리셋
        if (nowActive < _activatedDots)
        {
            for (int i = nowActive; i < _activatedDots; i++)
            {
                dotImages[i].color = dotInactive;
                dotImages[i].rectTransform.sizeDelta = Vector2.one * 5f;
                dotImages[i].transform.localScale    = Vector3.one;
            }
            if (nowActive < dotImages.Length)
            {
                dotImages[nowActive].color = dotNext;
                dotImages[nowActive].rectTransform.sizeDelta = Vector2.one * 7f;
            }
        }

        _activatedDots = nowActive;
    }

    IEnumerator ActivateDot(int i)
    {
        // 크기·색상 전환
        yield return StartCoroutine(AnimateDot(dotImages[i], dotActive, 10f, 0.15f));
        // 펀치 스케일
        StartCoroutine(PunchScale(dotImages[i].transform, 0.4f, 0.35f));
        // 다음 도트 예고
        if (i + 1 < dotImages.Length)
        {
            dotImages[i + 1].color = dotNext;
            dotImages[i + 1].rectTransform.sizeDelta = Vector2.one * 7f;
        }
    }

    void ResetDots()
    {
        if (dotImages == null) return;
        for (int i = 0; i < dotImages.Length; i++)
        {
            if (dotImages[i] == null) continue;
            dotImages[i].color = dotInactive;
            dotImages[i].rectTransform.sizeDelta = Vector2.one * 5f;
            dotImages[i].transform.localScale    = Vector3.one;
        }
        if (dotImages.Length > 0 && dotImages[0] != null)
        {
            dotImages[0].color = dotNext;
            dotImages[0].rectTransform.sizeDelta = Vector2.one * 7f;
        }
    }

    // ── 완료 연출 ──────────────────────────────────────────
    IEnumerator CompleteSequence()
    {
        if (_completed) yield break;
        _completed = true;

        // guide 텍스트 숨김 (completeText가 별도로 페이드인)
        SetGuide("");

        // 1. 링 Scale Up → 복귀
        yield return StartCoroutine(ScaleTo(ringFill.transform, 1.06f, 0.20f));
        yield return StartCoroutine(ScaleTo(ringFill.transform, 1.00f, 0.15f));

        // 2. 전체 도트 펀치
        foreach (var img in dotImages)
            StartCoroutine(PunchScale(img.transform, 0.35f, 0.4f));

        // 3. "Complete!" 페이드인
        if (completeText != null)
            yield return StartCoroutine(FadeGraphic(completeText, 1f, 0.5f));

        // 4. 잠시 유지
        yield return new WaitForSeconds(completePause);

        // 5. 페이드 아웃 패널
        if (fadePanel != null)
        {
            fadePanel.gameObject.SetActive(true);
            yield return StartCoroutine(FadeGraphic(fadePanel, 1f, fadeDuration));
        }

        // 6. 완료 연출이 끝난 뒤 다음 Phase로 전환
        // AdvancePhase가 이 오브젝트를 비활성화하므로, ScenarioManager에 위임
        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.Invoke("AdvancePhase", 0.05f);
    }

    // ── 코루틴 애니메이션 (DOTween 대체) ──────────────────
    IEnumerator AnimateDot(Image img, Color targetColor, float targetSize, float dur)
    {
        float t = 0f;
        Color  sc = img.color;
        Vector2 ss = img.rectTransform.sizeDelta;
        Vector2 es = Vector2.one * targetSize;
        while (t < dur)
        {
            t += Time.deltaTime;
            float r = t / dur;
            img.color = Color.Lerp(sc, targetColor, r);
            img.rectTransform.sizeDelta = Vector2.Lerp(ss, es, r);
            yield return null;
        }
        img.color = targetColor;
        img.rectTransform.sizeDelta = es;
    }

    IEnumerator ScaleTo(Transform tr, float target, float dur)
    {
        float t = 0f;
        Vector3 s = tr.localScale;
        Vector3 e = Vector3.one * target;
        while (t < dur) { t += Time.deltaTime; tr.localScale = Vector3.Lerp(s, e, t / dur); yield return null; }
        tr.localScale = e;
    }

    IEnumerator PunchScale(Transform tr, float amount, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float punch = Mathf.Sin(t / dur * Mathf.PI) * amount;
            tr.localScale = Vector3.one * (1f + punch);
            yield return null;
        }
        tr.localScale = Vector3.one;
    }

    IEnumerator FadeGraphic(Graphic g, float target, float dur)
    {
        float t = 0f;
        Color c = g.color;
        float s = c.a;
        while (t < dur)
        {
            t += Time.deltaTime;
            c.a = Mathf.Lerp(s, target, t / dur);
            g.color = c;
            yield return null;
        }
        c.a = target;
        g.color = c;
    }

    void PlayIdleVideo()
    {
        if (idleScreen == null) return;
        var player = idleScreen.GetComponent<VideoPlayer>();
        if (player == null) return;

        player.isLooping = true;
        player.playOnAwake = true;
        player.audioOutputMode = VideoAudioOutputMode.Direct;
        if (player.audioTrackCount > 0)
        {
            player.EnableAudioTrack(0, true);
            player.SetDirectAudioMute(0, false);
            player.SetDirectAudioVolume(0, 1f);
        }
        if (!player.isPlaying)
            player.Play();
    }

    void StopIdleVideo()
    {
        if (idleScreen == null) return;
        var player = idleScreen.GetComponent<VideoPlayer>();
        if (player != null && player.isPlaying)
            player.Stop();
    }

    // ── Sprite 런타임 생성 ─────────────────────────────────
    void InitSprites()
    {
        var ringSprite   = CreateRingSprite(512, 196f, 3f);
        var circleSprite = CreateCircleSprite(64);

        if (ringTrack != null) { ringTrack.sprite = ringSprite; ringTrack.color = new Color(1f, 1f, 1f, 0.22f); }
        if (ringFill  != null)
        {
            ringFill.sprite        = ringSprite;
            ringFill.color         = new Color(1f, 1f, 1f, 0.90f);
            ringFill.type          = Image.Type.Filled;
            ringFill.fillMethod    = Image.FillMethod.Radial360;
            ringFill.fillOrigin    = (int)Image.Origin360.Top;
            ringFill.fillClockwise = true;
            ringFill.fillAmount    = 0f;
        }
        if (dotImages != null)
        {
            foreach (var img in dotImages)
                if (img != null) img.sprite = circleSprite;
        }
    }

    void PlaceDots()
    {
        if (dotRects == null) return;
        float radius = 196f;
        for (int i = 0; i < dotRects.Length; i++)
        {
            if (dotRects[i] == null) continue;
            float angle = 90f - (360f / 8f) * i;   // 12시(90°)부터 시계방향
            float rad   = angle * Mathf.Deg2Rad;
            dotRects[i].anchoredPosition = new Vector2(
                Mathf.Cos(rad) * radius,
                Mathf.Sin(rad) * radius
            );
        }
    }

    Sprite CreateRingSprite(int size, float centerRadius, float thickness)
    {
        var tex  = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float cx = size * 0.5f;
        float innerR = centerRadius - thickness * 0.5f;
        float outerR = centerRadius + thickness * 0.5f;
        var px   = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cx) * (y - cx));
            px[y * size + x] = (d >= innerR && d <= outerR) ? Color.white : Color.clear;
        }
        tex.SetPixels(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    Sprite CreateCircleSprite(int size)
    {
        var tex  = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float cx = size * 0.5f;
        var px   = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cx) * (y - cx));
            px[y * size + x] = d <= cx ? Color.white : Color.clear;
        }
        tex.SetPixels(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // ── 유틸 ───────────────────────────────────────────────
    void SetActive(GameObject go, bool v) { if (go != null) go.SetActive(v); }
    void SetAlpha(TMP_Text t, float a)    { var c = t.color; c.a = a; t.color = c; }
}
