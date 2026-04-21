using UnityEngine;
using System.Collections;

/// <summary>
/// 원기둥(기둥) 오브젝트에 부착합니다.
/// 망치질 3번으로 기둥머리를 탁탁탁! 맞춰 고정하는 인터랙션.
/// X/Z 위치는 절대 변경하지 않고 Y축만 이동합니다.
/// </summary>
public class PillarCapPlacer : MonoBehaviour
{
    [Header("기둥머리 오브젝트")]
    [Tooltip("씬에 배치된 기둥머리 오브젝트를 드래그하세요.")]
    public Transform pillarCap;

    [Header("─── 거리 설정 ───────────────────────────")]
    [Tooltip("기둥머리가 총 내려오는 거리 (m)\n1·2번 타격: 이 값의 1/3씩 내려옴\n3번 타격: 나머지를 탁! 스냅")]
    public float totalDropDistance = 0.5f;

    [Tooltip("타격 1회당 내려오는 거리를 직접 지정 (m)\n0 이면 totalDropDistance 자동 분배")]
    public float stepDownDistance = 0f;

    [Tooltip("망치질 감지 유효 반경 (m)")]
    public float detectionRadius = 0.6f;

    [Header("─── 타이밍 설정 ──────────────────────────")]
    [Tooltip("완전히 고정되기까지 필요한 망치질 횟수")]
    public int requiredStrikes = 3;

    [Tooltip("1·2번 타격 애니메이션 시간 (초) — 작을수록 경쾌함")]
    public float strikeDuration = 0.3f;

    [Tooltip("3번째 최종 스냅 시간 (초)")]
    public float finalSnapDuration = 0.4f;

    [Header("─── 피드백 설정 ──────────────────────────")]
    [Tooltip("타격 후 위로 튀는 높이 (클수록 힘겹게 버티는 느낌)")]
    public float bounceAmount = 0.12f;

    [Tooltip("마지막 정착 진동 강도")]
    public float vibIntensity = 0.025f;

    [Header("가이드 UI (선택)")]
    public GestureGuideUI gestureGuideUI;

    // ── 내부 상태 ─────────────────────────────────────────────────
    private int     _strikeCount = 0;
    private bool    _isFixed     = false;
    private bool    _isAnimating = false;

    private float   _startY;   // 에디터 배치 Y (시작 높이)
    private float   _targetY;  // 최종 고정 Y (기둥 상단)
    private float   _fixedX;   // X/Z는 처음부터 끝까지 이 값으로 고정
    private float   _fixedZ;
    // ──────────────────────────────────────────────────────────────

    void Start()
    {
        if (pillarCap == null)
        {
            Debug.LogWarning("[PillarCapPlacer] pillarCap이 설정되지 않았습니다.");
            return;
        }

        // X/Z는 기둥머리의 에디터 배치 위치로 영구 고정
        _fixedX = pillarCap.position.x;
        _fixedZ = pillarCap.position.z;

        // Y: 시작 위치에서 totalDropDistance만큼 아래가 최종 위치
        _startY  = pillarCap.position.y;
        _targetY = _startY - totalDropDistance;

        Debug.Log($"[PillarCapPlacer] 시작Y={_startY:F3}  최종Y={_targetY:F3}  총이동={totalDropDistance:F3}m");
    }

    // ── 외부 이벤트 ───────────────────────────────────────────────

    /// <summary>HammerStrikeDetector.OnHammerStrike 이벤트에 연결하세요.</summary>
    public void OnStrikeReceived(Vector3 strikePosition)
    {
        if (_isFixed || _isAnimating || pillarCap == null) return;

        // 기둥 위 유효 반경 체크 (X/Z 평면만)
        float dist = Vector2.Distance(
            new Vector2(strikePosition.x, strikePosition.z),
            new Vector2(_fixedX, _fixedZ)
        );
        if (dist > detectionRadius) return;

        _strikeCount++;
        Debug.Log($"[PillarCapPlacer] 타격 {_strikeCount}/{requiredStrikes}");

        if (_strikeCount >= requiredStrikes)
            StartCoroutine(FinalSnapAnimation());
        else
            StartCoroutine(StrikeStepAnimation());
    }

    // ── 애니메이션 ─────────────────────────────────────────────────

    /// <summary>1~2번째 타격: Y축으로 내려오고 통통 튐</summary>
    private IEnumerator StrikeStepAnimation()
    {
        _isAnimating = true;

        float fromY = pillarCap.position.y;

        // 이번 단계 목표 Y (항상 아래 방향)
        // stepDownDistance > 0 이면 그 값만큼, 아니면 totalDropDistance 균등 분배
        float step = stepDownDistance > 0f
            ? stepDownDistance
            : totalDropDistance / requiredStrikes;

        float toY = Mathf.Max(fromY - step, _targetY); // 최종 위치 아래로는 안 내려감

        // ① 빠르게 탁! 내려오기
        yield return MoveY(fromY, toY, strikeDuration * 0.4f, smooth: true);

        // ② 통통 튀기 (점점 줄어드는 3회 바운스)
        for (int i = 0; i < 3; i++)
        {
            float decay = 1f - (i / 3f);
            float upY   = toY + bounceAmount * decay;

            yield return MoveY(toY, upY, strikeDuration * 0.18f, smooth: false);
            yield return MoveY(upY, toY, strikeDuration * 0.18f, smooth: false);
        }

        SetY(toY);
        _isAnimating = false;
    }

    /// <summary>마지막 타격: 빠르게 탁! 스냅 후 정착 진동</summary>
    private IEnumerator FinalSnapAnimation()
    {
        _isAnimating = true;
        _isFixed     = true;

        float fromY = pillarCap.position.y;

        // ① 빠르게 최종 위치로 스냅
        yield return MoveY(fromY, _targetY, finalSnapDuration * 0.3f, smooth: true);

        // ② 살짝 지나쳤다가 돌아오는 오버슈트 (박히는 느낌)
        float overshootY = _targetY - bounceAmount * 0.4f;
        yield return MoveY(_targetY, overshootY, finalSnapDuration * 0.1f, smooth: false);
        yield return MoveY(overshootY, _targetY, finalSnapDuration * 0.15f, smooth: false);

        // ③ Y축만 잔진동
        float vibDuration = finalSnapDuration * 0.45f;
        float elapsed     = 0f;
        while (elapsed < vibDuration)
        {
            elapsed += Time.deltaTime;
            float decay = 1f - (elapsed / vibDuration);
            float vibY  = _targetY + Random.Range(-vibIntensity, vibIntensity) * decay;
            SetY(vibY);
            yield return null;
        }

        // 완전 고정
        SetY(_targetY);
        pillarCap.SetParent(transform);

        Debug.Log("[PillarCapPlacer] 기둥머리 완전 고정 완료!");
        gestureGuideUI?.OnPillarCapPlaced();

        // PillarController에 고정 완료 알림
        GetComponent<PillarController>()?.OnCapFixed();

        _isAnimating = false;
    }

    // ── 헬퍼 ───────────────────────────────────────────────────────

    /// <summary>Y축만 이동하는 코루틴. X/Z는 _fixedX/_fixedZ로 고정.</summary>
    private IEnumerator MoveY(float fromY, float toY, float duration, bool smooth)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float raw = Mathf.Clamp01(elapsed / duration);
            float t   = smooth ? Mathf.SmoothStep(0f, 1f, raw) : raw;
            SetY(Mathf.Lerp(fromY, toY, t));
            yield return null;
        }
        SetY(toY);
    }

    /// <summary>X/Z 고정 상태로 Y만 설정.</summary>
    private void SetY(float y)
    {
        pillarCap.position = new Vector3(_fixedX, y, _fixedZ);
    }

    public void ResetCap()
    {
        StopAllCoroutines();
        _strikeCount = 0;
        _isFixed     = false;
        _isAnimating = false;
        if (pillarCap != null)
        {
            pillarCap.SetParent(null);
            SetY(_startY);
        }
    }

    void OnDrawGizmosSelected()
    {
        // 감지 반경 표시
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        // Play 중: 기둥머리 현재 위치 → 최종 위치 연결선
        if (Application.isPlaying && pillarCap != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(pillarCap.position, new Vector3(_fixedX, _targetY, _fixedZ));
        }
    }
}
