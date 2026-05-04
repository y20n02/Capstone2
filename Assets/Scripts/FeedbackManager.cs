using UnityEngine;
using System.Collections;

/// <summary>
/// 모든 인터랙션의 시각 피드백을 담당합니다.
/// 색상 체계:
///   흰색  = Idle       / 하늘색 = InRange
///   파랑  = Held        / 노랑   = SnapReady
///   초록  = Success     / 빨강   = Fail
///   금색  = Fixed (완성)
///
/// [사용법] FeedbackManager.Instance.Flash(renderer, FeedbackType.Success);
/// </summary>
public class FeedbackManager : MonoBehaviour
{
    public static FeedbackManager Instance { get; private set; }

    [Header("피드백 색상 팔레트")]
    public Color colorIdle      = new Color(1.00f, 1.00f, 1.00f, 1f);
    public Color colorInRange   = new Color(0.50f, 0.85f, 1.00f, 1f); // 하늘색
    public Color colorHeld      = new Color(0.20f, 0.60f, 1.00f, 1f); // 파랑
    public Color colorSnapReady = new Color(1.00f, 0.92f, 0.20f, 1f); // 노랑
    public Color colorSuccess   = new Color(0.20f, 1.00f, 0.40f, 1f); // 초록
    public Color colorFail      = new Color(1.00f, 0.25f, 0.20f, 1f); // 빨강
    public Color colorFixed     = new Color(1.00f, 0.80f, 0.20f, 1f); // 금색

    [Header("플래시 설정")]
    [Tooltip("Flash 애니메이션 지속 시간 (초)")]
    public float flashDuration = 0.5f;

    [Header("진행도 링 (선택)")]
    [Tooltip("기둥 고정 진행도 링 프리팹 (없으면 색상만 사용)")]
    public GameObject progressRingPrefab;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    // ── 공개 API ──────────────────────────────────────────────────

    /// <summary>렌더러 색상을 상태에 맞게 즉시 변경.</summary>
    public void SetState(Renderer rend, FeedbackState state)
    {
        if (rend == null) return;
        SetColor(rend, StateToColor(state));
    }

    /// <summary>깜빡임 플래시 (성공=초록, 실패=빨강).</summary>
    public void Flash(Renderer rend, bool success, System.Action onComplete = null)
    {
        if (rend == null) return;
        StartCoroutine(FlashRoutine(rend, success ? colorSuccess : colorFail, onComplete));
    }

    /// <summary>망치질 타격 피드백 (흰색 순간 플래시).</summary>
    public void HitFlash(Renderer rend)
    {
        if (rend == null) return;
        StartCoroutine(HitFlashRoutine(rend));
    }

    /// <summary>진행도 표시 (0/3 → 1/3 → 2/3 → 완성).</summary>
    public void ShowProgress(Renderer rend, int current, int total)
    {
        if (rend == null) return;

        // 진행도에 따라 색이 흰색 → 노랑 → 주황 → 초록으로 변함
        float t = (float)current / total;
        Color progressColor = Color.Lerp(colorIdle, colorSuccess, t);

        // 마지막 타격이면 금색 플래시
        if (current >= total)
            StartCoroutine(FlashRoutine(rend, colorFixed, null));
        else
            SetColor(rend, progressColor);
    }

    /// <summary>스냅 가능 구역 진입 피드백 (펄스 효과).</summary>
    public void StartSnapPulse(Renderer rend)
    {
        if (rend == null) return;
        StopCoroutine("SnapPulseRoutine");
        StartCoroutine(SnapPulseRoutine(rend));
    }

    public void StopSnapPulse(Renderer rend)
    {
        if (rend == null) return;
        StopCoroutine("SnapPulseRoutine");
        SetColor(rend, colorIdle);
    }

    // ── 내부 코루틴 ───────────────────────────────────────────────

    private IEnumerator FlashRoutine(Renderer rend, Color flashColor, System.Action onComplete)
    {
        Color original = GetColor(rend);

        // 빠르게 플래시 색으로
        float elapsed = 0f;
        float halfTime = flashDuration * 0.3f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            SetColor(rend, Color.Lerp(original, flashColor, elapsed / halfTime));
            yield return null;
        }
        SetColor(rend, flashColor);

        yield return new WaitForSeconds(flashDuration * 0.2f);

        // 원래 색으로 복귀
        elapsed = 0f;
        while (elapsed < halfTime)
        {
            elapsed += Time.deltaTime;
            SetColor(rend, Color.Lerp(flashColor, original, elapsed / halfTime));
            yield return null;
        }
        SetColor(rend, original);

        onComplete?.Invoke();
    }

    private IEnumerator HitFlashRoutine(Renderer rend)
    {
        Color original = GetColor(rend);
        SetColor(rend, Color.white);
        yield return new WaitForSeconds(0.06f);
        SetColor(rend, original);
    }

    private IEnumerator SnapPulseRoutine(Renderer rend)
    {
        while (true)
        {
            float elapsed = 0f;
            while (elapsed < 0.6f)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.PingPong(elapsed * 2f, 1f);
                SetColor(rend, Color.Lerp(colorIdle, colorSnapReady, t));
                yield return null;
            }
        }
    }

    // ── 헬퍼 ──────────────────────────────────────────────────────

    private static MaterialPropertyBlock _mpb;

    private static MaterialPropertyBlock MPB
    {
        get
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            return _mpb;
        }
    }

    private void SetColor(Renderer rend, Color color)
    {
        MPB.SetColor("_BaseColor", color);      // URP Lit
        MPB.SetColor("_EmissionColor", color * 0.15f); // 은은한 발광
        rend.SetPropertyBlock(MPB);
    }

    private Color GetColor(Renderer rend)
    {
        rend.GetPropertyBlock(MPB);
        return MPB.HasColor("_BaseColor") ? MPB.GetColor("_BaseColor") : Color.white;
    }

    public Color StateToColor(FeedbackState state) => state switch
    {
        FeedbackState.Idle      => colorIdle,
        FeedbackState.InRange   => colorInRange,
        FeedbackState.Held      => colorHeld,
        FeedbackState.SnapReady => colorSnapReady,
        FeedbackState.Success   => colorSuccess,
        FeedbackState.Fail      => colorFail,
        FeedbackState.Fixed     => colorFixed,
        _                       => colorIdle
    };
}

public enum FeedbackState
{
    Idle, InRange, Held, SnapReady, Success, Fail, Fixed
}
