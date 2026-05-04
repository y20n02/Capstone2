using UnityEngine;

/// <summary>
/// 한옥 칸(間) 단위 격자 스냅 시스템.
/// HanokManager 오브젝트에 부착하세요.
///
/// [나중에 한옥 전체 적용 시]
/// gridCols / gridRows 값만 바꾸면 칸 수 조절 가능.
/// 이 오브젝트의 transform.position이 한옥 중심점이 됩니다.
/// </summary>
public class SnapGrid : MonoBehaviour
{
    [Header("격자 설정")]
    [Tooltip("가로(X) 칸 수 (기본 한옥: 3)")]
    public int gridCols = 3;

    [Tooltip("세로(Z) 칸 수 (기본 한옥: 2)")]
    public int gridRows = 2;

    [Tooltip("한 칸의 크기 (m). 한옥 기준 약 2.4~3.6m")]
    public float kanSize = 3.0f;

    [Tooltip("스냅 감지 반경. 이 안에 들어오면 격자에 붙음")]
    public float snapRadius = 0.8f;

    [Header("시각화")]
    public bool showGridGizmos = true;
    public Color gridColor     = new Color(1f, 1f, 0f, 0.4f);
    public Color snapColor     = new Color(0f, 1f, 0.5f, 0.8f);

    // ── 격자 슬롯 상태 ────────────────────────────────────────────
    private bool[] _slotOccupied; // true = 이미 기둥이 배치된 슬롯

    void Awake()
    {
        _slotOccupied = new bool[gridCols * gridRows];
    }

    // ── 공개 API ──────────────────────────────────────────────────

    /// <summary>
    /// worldPos에서 가장 가까운 격자 슬롯을 찾아 스냅 위치와 인덱스를 반환.
    /// snapRadius 밖이면 null 반환.
    /// </summary>
    public bool TryGetSnapPosition(Vector3 worldPos, out Vector3 snapPos, out int slotIndex)
    {
        float   bestDist  = snapRadius;
        int     bestIdx   = -1;
        Vector3 bestPos   = worldPos;

        for (int i = 0; i < gridCols * gridRows; i++)
        {
            if (_slotOccupied[i]) continue; // 이미 차있는 슬롯 스킵

            Vector3 slotWorld = SlotToWorld(i);
            float   dist      = Vector2.Distance(
                new Vector2(worldPos.x, worldPos.z),
                new Vector2(slotWorld.x, slotWorld.z)
            );

            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx  = i;
                bestPos  = slotWorld;
            }
        }

        if (bestIdx >= 0)
        {
            snapPos   = bestPos;
            slotIndex = bestIdx;
            return true;
        }

        snapPos   = worldPos;
        slotIndex = -1;
        return false;
    }

    /// <summary>슬롯을 점유 상태로 표시.</summary>
    public void OccupySlot(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _slotOccupied.Length)
            _slotOccupied[slotIndex] = true;
    }

    /// <summary>슬롯 점유 해제 (기둥 제거 시).</summary>
    public void FreeSlot(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _slotOccupied.Length)
            _slotOccupied[slotIndex] = false;
    }

    /// <summary>모든 Fixed 기둥의 월드 위치 반환 (지붕 시스템에서 사용).</summary>
    public Vector3[] GetAllSlotPositions()
    {
        Vector3[] positions = new Vector3[gridCols * gridRows];
        for (int i = 0; i < positions.Length; i++)
            positions[i] = SlotToWorld(i);
        return positions;
    }

    // ── 내부 헬퍼 ─────────────────────────────────────────────────

    private Vector3 SlotToWorld(int index)
    {
        int col = index % gridCols;
        int row = index / gridCols;

        // 격자를 중앙 정렬
        float offsetX = (gridCols - 1) * kanSize * 0.5f;
        float offsetZ = (gridRows - 1) * kanSize * 0.5f;

        return transform.position + new Vector3(
            col * kanSize - offsetX,
            0f,
            row * kanSize - offsetZ
        );
    }

    // ── 씬 뷰 시각화 ──────────────────────────────────────────────

    void OnDrawGizmos()
    {
        if (!showGridGizmos) return;

        for (int i = 0; i < gridCols * gridRows; i++)
        {
            Vector3 pos = SlotToWorld(i);
            bool occupied = (_slotOccupied != null) && _slotOccupied[i];

            Gizmos.color = occupied ? new Color(1f, 0.3f, 0.3f, 0.5f) : gridColor;

            // 슬롯 마커
            Gizmos.DrawWireCube(pos, new Vector3(0.3f, 0.05f, 0.3f));

            // 칸 영역 테두리
            Gizmos.color = new Color(gridColor.r, gridColor.g, gridColor.b, 0.15f);
            Gizmos.DrawWireCube(pos, new Vector3(kanSize, 0.02f, kanSize));
        }
    }
}
