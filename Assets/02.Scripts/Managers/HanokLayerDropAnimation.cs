using System.Collections;
using UnityEngine;

/// <summary>
/// 한옥 레이어 드롭 애니메이션
/// 각 레이어 부모 오브젝트를 높은 위치에서 제자리로 떨어뜨리는 연출
/// 
/// 사용법:
///   1. 씬의 빈 오브젝트에 이 스크립트를 붙인다
///   2. Inspector에서 layers 배열에 Layer_01 → Layer_02 → Layer_03 순서로 드래그
///   3. Play 시 자동 재생, 또는 TriggerAnimation() 호출로 수동 트리거
/// </summary>
public class HanokLayerDropAnimation : MonoBehaviour
{
    [Header("레이어 오브젝트 (순서 중요: 기단 → 기둥 → 지붕)")]
    public GameObject[] layers;

    [Header("애니메이션 설정")]
    [Tooltip("각 레이어가 시작하는 높이 오프셋 (Y축, 미터)")]
    public float dropHeight = 6f;

    [Tooltip("한 레이어가 내려오는 데 걸리는 시간 (초)")]
    public float dropDuration = 0.7f;

    [Tooltip("레이어 간 딜레이 (초) — 앞 레이어 착지 후 다음 레이어 시작까지")]
    public float delayBetweenLayers = 0.25f;

    [Tooltip("착지 시 약간 눌렸다 올라오는 바운스 강도 (0 = 없음)")]
    [Range(0f, 0.3f)]
    public float bounceAmount = 0.12f;

    [Tooltip("Play 시 자동 시작 여부 (시나리오 7단계에서 ScenarioManager가 TriggerAnimation() 호출)")]
    public bool playOnStart = false;

    // 각 레이어의 최종(원래) 로컬 Y 포지션 저장
    private float[] finalY;
    private bool isPlaying = false;

    void Start()
    {
        CacheOriginalPositions();

        if (playOnStart)
            TriggerAnimation();
    }

    // 씬에서 수동으로 호출하거나 버튼 OnClick에 연결 가능
    public void TriggerAnimation()
    {
        if (isPlaying) return;
        StartCoroutine(PlaySequence());
    }

    // ─────────────────────────────────────────
    // 내부 구현
    // ─────────────────────────────────────────

    void CacheOriginalPositions()
    {
        finalY = new float[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] == null) continue;
            finalY[i] = layers[i].transform.localPosition.y;

            // 시작 전 위로 올려두기 + 비활성화
            SetLayerY(i, finalY[i] + dropHeight);
            layers[i].SetActive(false);
        }
    }

    IEnumerator PlaySequence()
    {
        isPlaying = true;

        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i] == null) continue;

            // 레이어 활성화
            layers[i].SetActive(true);

            // 드롭 애니메이션
            yield return StartCoroutine(DropLayer(i));

            // 다음 레이어 전 대기
            if (i < layers.Length - 1)
                yield return new WaitForSeconds(delayBetweenLayers);
        }

        isPlaying = false;
    }

    IEnumerator DropLayer(int index)
    {
        float startY = finalY[index] + dropHeight;
        float targetY = finalY[index];
        float elapsed = 0f;

        while (elapsed < dropDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dropDuration);

            // EaseOutQuart — 빠르게 떨어지다 쿵 박히는 느낌
            float eased = EaseOutQuart(t);
            float currentY = Mathf.Lerp(startY, targetY, eased);
            SetLayerY(index, currentY);

            yield return null;
        }

        // 착지 확정
        SetLayerY(index, targetY);

        // 바운스 (옵션)
        if (bounceAmount > 0.001f)
            yield return StartCoroutine(Bounce(index, targetY));
    }

    IEnumerator Bounce(int index, float baseY)
    {
        // 아래로 살짝 → 원위치 (눌렸다 올라오는 느낌)
        float bounceDuration = 0.18f;
        float elapsed = 0f;

        while (elapsed < bounceDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / bounceDuration;
            // sin 커브로 내려갔다 올라오기
            float offset = -bounceAmount * Mathf.Sin(t * Mathf.PI);
            SetLayerY(index, baseY + offset);
            yield return null;
        }

        SetLayerY(index, baseY);
    }

    void SetLayerY(int index, float y)
    {
        Vector3 pos = layers[index].transform.localPosition;
        pos.y = y;
        layers[index].transform.localPosition = pos;
    }

    // ─────────────────────────────────────────
    // 이징 함수 (t: 0→1 입력, 출력: 0→1)
    // ─────────────────────────────────────────

    // 빠르게 떨어지다 딱 박히는 느낌 — 가장 추천
    static float EaseOutQuart(float t)
    {
        return 1f - Mathf.Pow(1f - t, 4f);
    }

    // 더 부드럽게 원하면 이걸로 교체
    static float EaseOutCubic(float t)
    {
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    // 스프링처럼 약간 오버슈트 원하면 이걸로 교체
    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

#if UNITY_EDITOR
    // 에디터에서 미리보기 리셋 버튼용
    [ContextMenu("Reset to Start Position")]
    void ResetToStart()
    {
        StopAllCoroutines();
        isPlaying = false;
        CacheOriginalPositions();
    }

    [ContextMenu("Preview Animation")]
    void PreviewAnimation()
    {
        ResetToStart();
        TriggerAnimation();
    }
#endif
}
