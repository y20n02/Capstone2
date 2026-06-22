using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;

/// <summary>
/// Phase 0 손 인식 진행도 UI — 원형 링(HandRingController) 대체.
/// IntroHandDetectTrigger.Progress(0~1)를 읽어, 6개 라인 드로잉 레이어
/// (바닥→기둥만→기둥→벽→지붕→소나무)를 단계별 팝인으로 쌓아 한옥을 완성한다.
///
/// 진행도가 (i+1)/N 을 넘으면 레이어 i가 위에서 떨어져 쌓이고(정방향),
/// 진행도가 그 아래로 내려가면 레이어 i가 위로 올라가 사라진다(역재생).
/// 즉 IntroHandDetectTrigger가 손을 떼며 진행도를 되감으면 한옥이 거꾸로 해체되고,
/// 다시 손을 올리면 그 지점부터 이어서 쌓인다.
///
/// 레이어 6장은 같은 viewBox(preserveViewport)를 공유하므로 동일한 RectTransform에
/// 겹쳐두면 픽셀 단위로 정렬된다.
/// </summary>
public class HanokStackController : MonoBehaviour
{
    // ── 참조 ──────────────────────────────────────────────
    [Header("손 인식 트리거")]
    public IntroHandDetectTrigger handTrigger;

    [Header("한옥 레이어 (아래→위 순서: 바닥, 기둥만, 기둥, 벽, 지붕, 소나무)")]
    public Image[] layers;

    [Header("화면 요소")]
    public GameObject       idleScreen;    // 대기 화면 (intro_bg)
    public GameObject       stackRoot;      // 6개 레이어를 담는 루트
    public TextMeshProUGUI  guideText;
    public TextMeshProUGUI  completeText;   // 완료 텍스트
    public Image            fadePanel;      // 전환 페이드 패널

    [Header("메시지 (인스펙터에서 바로 수정 가능)")]
    [Tooltip("스캔(건축) 진행 중 Guide_Text 에 표시될 문구")]
    public string scanningMessage = "재료 찾는중";
    [Tooltip("건축 완료 시 CompleteText 에 표시될 문구")]
    public string completeMessage = "건축 준비 완료!";

    [Header("레이어 낙하 연출 (위→아래 적층)")]
    [Tooltip("레이어가 떨어지기 시작하는 높이 (px, 최종 위치보다 위쪽). 역재생 시에는 이 높이만큼 위로 올라가며 사라진다.")]
    public float dropHeight   = 140f;
    [Tooltip("낙하 시간 (초). 역재생(올라가며 사라짐)도 같은 시간을 쓴다.")]
    public float dropDuration = 0.45f;
    [Tooltip("착지 시 반동 — 아래로 살짝 눌렸다 복귀하는 크기 (px). 0이면 반동 없음 (그냥 내려옴)")]
    public float landBounce   = 0f;

    [Header("전환 연출")]
    public float idleFadeDuration = 0.5f;   // idle 화면 페이드아웃 시간
    public float scanStartDelay   = 0.3f;   // 페이드 후 등장까지 대기

    [Header("완료 연출")]
    public float completePause  = 0.6f;
    public float fadeDuration   = 0.5f;

    // ── 내부 상태 ──────────────────────────────────────────
    private bool _completed     = false;
    private int  _revealedCount = 0;
    private bool _wasScanning   = false;
    private Coroutine _transitionRoutine;
    private float _progressOffset = 0f;
    private Vector3 _stackRootBaseScale = Vector3.one;   // 씬에서 키워둔 stackRoot 스케일 (완성 펀치가 이 값 기준으로 동작)
    private Coroutine[] _layerAnim;                      // 레이어별 진행 중인 낙하/역낙하 코루틴 (정·역 토글 충돌 방지)

    int LayerCount => layers != null ? layers.Length : 0;

    // 레이어 i는 진행도가 (i+1)/N 을 넘을 때 등장 (마지막 장은 100% 시점)
    float LayerThreshold(int i) => (i + 1f) / Mathf.Max(1, LayerCount);

    // ─────────────────────────────────────────────────────
    void Awake()
    {
        _layerAnim = new Coroutine[LayerCount];
        HideAllLayers();
        if (completeText != null) SetAlpha(completeText, 0f);
        // 씬에서 설정한 stackRoot 크기 기억 — 완성 펀치가 1.0으로 되돌리지 않고 이 크기를 유지하도록.
        if (stackRoot != null) _stackRootBaseScale = stackRoot.transform.localScale;
    }

    void OnEnable()
    {
        SetIdleState();

        if (handTrigger != null)
        {
            // 완료 연출(CompleteSequence)이 완료 텍스트 표시 후 직접 AdvancePhase 하므로,
            // 트리거가 스캔 완료 즉시 페이즈를 넘기지 않도록 끈다 (완료 UI 건너뛰는 문제 방지).
            handTrigger.autoAdvanceOnComplete = false;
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
        if (!_wasScanning) return;

        float p = handTrigger.Progress;
        float visualP = (_progressOffset < 1f)
            ? Mathf.Clamp01((p - _progressOffset) / (1f - _progressOffset))
            : 1f;
        UpdateLayers(visualP);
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

    void OnScanComplete()
    {
        StartCoroutine(CompleteSequence());
    }

    // ── idle → 스캔 전환 연출 ──────────────────────────────
    IEnumerator TransitionToScan()
    {
        var idleGraphic = idleScreen != null ? idleScreen.GetComponent<Graphic>() : null;
        if (idleGraphic != null)
            yield return StartCoroutine(FadeGraphic(idleGraphic, 0f, idleFadeDuration));

        StopIdleVideo();
        SetActive(idleScreen, false);

        yield return new WaitForSeconds(scanStartDelay);

        _progressOffset = handTrigger != null ? handTrigger.Progress : 0f;
        SetActive(stackRoot, true);
        SetGuide(scanningMessage);
        _wasScanning = true;
        _transitionRoutine = null;
    }

    // ── 상태 관리 ──────────────────────────────────────────
    void SetIdleState()
    {
        if (idleScreen != null)
        {
            var graphic = idleScreen.GetComponent<Graphic>();
            if (graphic != null) { var c = graphic.color; c.a = 1f; graphic.color = c; }
        }
        SetActive(idleScreen, true);
        PlayIdleVideo();
        SetActive(stackRoot, false);
        HideAllLayers();
        SetGuide("");
        _revealedCount  = 0;
        _wasScanning    = false;
        _progressOffset = 0f;
    }

    void SetGuide(string msg)
    {
        if (guideText != null) guideText.text = msg;
    }

    // ── 레이어 업데이트 (정방향 쌓기 / 역재생 해제 모두 처리) ──
    void UpdateLayers(float progress)
    {
        int nowRevealed = 0;
        for (int i = 0; i < LayerCount; i++)
            if (progress >= LayerThreshold(i)) nowRevealed = i + 1;

        // 진행도 상승(정방향): 새 레이어가 위에서 떨어져 쌓인다.
        while (_revealedCount < nowRevealed)
        {
            RevealLayer(_revealedCount);
            _revealedCount++;
        }
        // 진행도 하락(역재생): 가장 최근에 쌓인 레이어부터 거꾸로 빠진다.
        while (_revealedCount > nowRevealed)
        {
            _revealedCount--;
            HideLayer(_revealedCount);
        }
    }

    void RevealLayer(int i)
    {
        if (i < 0 || i >= LayerCount || layers[i] == null) return;
        StopLayerAnim(i);
        bool wasActive = layers[i].gameObject.activeSelf;
        layers[i].gameObject.SetActive(true);
        SetGraphicAlpha(layers[i], 1f);
        // 새로 등장하는 레이어는 화면 위에서 시작. 역재생 중이던 레이어면 현재 위치에서 이어서 내려온다.
        if (!wasActive)
            layers[i].rectTransform.anchoredPosition = Vector2.up * dropHeight;
        _layerAnim[i] = StartCoroutine(MoveLayer(i, Vector2.zero, true));
    }

    // 역재생 — 레이어가 위로 다시 올라가 사라진다 (정방향 낙하의 반대).
    void HideLayer(int i)
    {
        if (i < 0 || i >= LayerCount || layers[i] == null) return;
        if (!layers[i].gameObject.activeSelf) return;
        StopLayerAnim(i);
        _layerAnim[i] = StartCoroutine(MoveLayer(i, Vector2.up * dropHeight, false));
    }

    void StopLayerAnim(int i)
    {
        if (_layerAnim == null || i < 0 || i >= _layerAnim.Length) return;
        if (_layerAnim[i] != null)
        {
            StopCoroutine(_layerAnim[i]);
            _layerAnim[i] = null;
        }
    }

    void HideAllLayers()
    {
        if (layers == null) return;
        for (int i = 0; i < layers.Length; i++)
        {
            StopLayerAnim(i);
            var img = layers[i];
            if (img == null) continue;
            img.transform.localScale = Vector3.one;
            img.rectTransform.anchoredPosition = Vector2.zero;
            img.gameObject.SetActive(false);
        }
    }

    // ── 완료 연출 ──────────────────────────────────────────
    IEnumerator CompleteSequence()
    {
        if (_completed) yield break;
        _completed = true;

        SetGuide("");

        // 혹시 아직 안 뜬 레이어가 있으면 모두 채워 완성
        for (int i = _revealedCount; i < LayerCount; i++)
            RevealLayer(i);
        _revealedCount = LayerCount;

        // 완성된 한옥 전체 펀치
        if (stackRoot != null)
        {
            // 키워둔 기본 크기 기준으로 펀치 (절대 1.0이 아니라 base*1.05 → base 로 복귀)
            yield return StartCoroutine(ScaleTo(stackRoot.transform, _stackRootBaseScale * 1.05f, 0.18f));
            yield return StartCoroutine(ScaleTo(stackRoot.transform, _stackRootBaseScale, 0.15f));
        }

        // 완료 문구 페이드인
        if (completeText != null)
        {
            completeText.text = completeMessage;
            yield return StartCoroutine(FadeGraphic(completeText, 1f, 0.5f));
        }

        yield return new WaitForSeconds(completePause);

        if (fadePanel != null)
        {
            fadePanel.gameObject.SetActive(true);
            yield return StartCoroutine(FadeGraphic(fadePanel, 1f, fadeDuration));
        }

        // 다음 Phase로 전환 (AdvancePhase가 이 오브젝트를 비활성화하므로 위임)
        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.Invoke("AdvancePhase", 0.05f);
    }

    // ── 코루틴 애니메이션 ─────────────────────────────────
    // 레이어를 현재 위치에서 target 으로 이동.
    //   reveal=true  → 정방향(쌓기): 안착 후 반동, 활성 유지.
    //   reveal=false → 역재생(해제): 위로 올라간 뒤 비활성화하고 제자리로 리셋.
    // 항상 현재 위치에서 시작하므로 정·역 토글을 반복해도 끊김 없이 이어진다.
    IEnumerator MoveLayer(int i, Vector2 target, bool reveal)
    {
        RectTransform rt = layers[i].rectTransform;
        Vector2 start = rt.anchoredPosition;

        float t = 0f;
        while (t < dropDuration)
        {
            t += Time.deltaTime;
            float r = Mathf.Clamp01(t / dropDuration);   // 선형 — 일정한 속도
            rt.anchoredPosition = Vector2.LerpUnclamped(start, target, r);
            yield return null;
        }
        rt.anchoredPosition = target;

        if (reveal)
        {
            // 착지 반동 (아래로 살짝 눌렸다 복귀)
            if (landBounce > 0f)
            {
                float bd = 0.14f, tt = 0f;
                while (tt < bd)
                {
                    tt += Time.deltaTime;
                    float b = Mathf.Sin(tt / bd * Mathf.PI) * landBounce;
                    rt.anchoredPosition = target + Vector2.down * b;
                    yield return null;
                }
                rt.anchoredPosition = target;
            }
        }
        else
        {
            // 역재생 종료 — 숨기고 다음 등장을 위해 제자리로 되돌린다.
            layers[i].gameObject.SetActive(false);
            rt.anchoredPosition = Vector2.zero;
        }

        _layerAnim[i] = null;
    }

    IEnumerator ScaleTo(Transform tr, Vector3 target, float dur)
    {
        float t = 0f;
        Vector3 s = tr.localScale;
        while (t < dur) { t += Time.deltaTime; tr.localScale = Vector3.Lerp(s, target, t / dur); yield return null; }
        tr.localScale = target;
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

    // ── 유틸 ───────────────────────────────────────────────
    void SetActive(GameObject go, bool v) { if (go != null) go.SetActive(v); }
    void SetAlpha(TMP_Text t, float a)    { var c = t.color; c.a = a; t.color = c; }
    void SetGraphicAlpha(Graphic g, float a) { var c = g.color; c.a = a; g.color = c; }
}
