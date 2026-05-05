using UnityEngine;

/// <summary>
/// ?쒖삦 移??? ?⑥쐞 寃⑹옄 ?ㅻ깄 ?쒖뒪??
/// HanokManager ?ㅻ툕?앺듃??遺李⑺븯?몄슂.
///
/// [?섏쨷???쒖삦 ?꾩껜 ?곸슜 ??
/// gridCols / gridRows 媛믩쭔 諛붽씀硫?移???議곗젅 媛??
/// ???ㅻ툕?앺듃??transform.position???쒖삦 以묒떖?먯씠 ?⑸땲??
/// </summary>
public class SnapGrid : MonoBehaviour
{
    [Header("寃⑹옄 ?ㅼ젙")]
    [Tooltip("媛濡?X) 移???(湲곕낯 ?쒖삦: 3)")]
    public int gridCols = 3;

    [Tooltip("?몃줈(Z) 移???(湲곕낯 ?쒖삦: 2)")]
    public int gridRows = 2;

    [Tooltip("??移몄쓽 ?ш린 (m). ?쒖삦 湲곗? ??2.4~3.6m")]
    public float kanSize = 3.0f;

    [Tooltip("?ㅻ깄 媛먯? 諛섍꼍. ???덉뿉 ?ㅼ뼱?ㅻ㈃ 寃⑹옄??遺숈쓬")]
    public float snapRadius = 0.8f;

    [Header("Inspector")]
    public bool showGridGizmos = true;
    public Color gridColor     = new Color(1f, 1f, 0f, 0.4f);
    public Color snapColor     = new Color(0f, 1f, 0.5f, 0.8f);

    // ?? 寃⑹옄 ?щ’ ?곹깭 ????????????????????????????????????????????
    private bool[] _slotOccupied; // true = ?대? 湲곕뫁??諛곗튂???щ’

    void Awake()
    {
        _slotOccupied = new bool[gridCols * gridRows];
    }

    // ?? 怨듦컻 API ??????????????????????????????????????????????????

    /// <summary>
    /// worldPos?먯꽌 媛??媛源뚯슫 寃⑹옄 ?щ’??李얠븘 ?ㅻ깄 ?꾩튂? ?몃뜳?ㅻ? 諛섑솚.
    /// snapRadius 諛뽰씠硫?null 諛섑솚.
    /// </summary>
    public bool TryGetSnapPosition(Vector3 worldPos, out Vector3 snapPos, out int slotIndex)
    {
        float   bestDist  = snapRadius;
        int     bestIdx   = -1;
        Vector3 bestPos   = worldPos;

        for (int i = 0; i < gridCols * gridRows; i++)
        {
            if (_slotOccupied[i]) continue; // ?대? 李⑥엳???щ’ ?ㅽ궢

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

    /// <summary>?щ’???먯쑀 ?곹깭濡??쒖떆.</summary>
    public void OccupySlot(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _slotOccupied.Length)
            _slotOccupied[slotIndex] = true;
    }

    /// <summary>?щ’ ?먯쑀 ?댁젣 (湲곕뫁 ?쒓굅 ??.</summary>
    public void FreeSlot(int slotIndex)
    {
        if (slotIndex >= 0 && slotIndex < _slotOccupied.Length)
            _slotOccupied[slotIndex] = false;
    }

    /// <summary>紐⑤뱺 Fixed 湲곕뫁???붾뱶 ?꾩튂 諛섑솚 (吏遺??쒖뒪?쒖뿉???ъ슜).</summary>
    public Vector3[] GetAllSlotPositions()
    {
        Vector3[] positions = new Vector3[gridCols * gridRows];
        for (int i = 0; i < positions.Length; i++)
            positions[i] = SlotToWorld(i);
        return positions;
    }

    // ?? ?대? ?ы띁 ?????????????????????????????????????????????????

    private Vector3 SlotToWorld(int index)
    {
        int col = index % gridCols;
        int row = index / gridCols;

        // 寃⑹옄瑜?以묒븰 ?뺣젹
        float offsetX = (gridCols - 1) * kanSize * 0.5f;
        float offsetZ = (gridRows - 1) * kanSize * 0.5f;

        return transform.position + new Vector3(
            col * kanSize - offsetX,
            0f,
            row * kanSize - offsetZ
        );
    }

    // ?? ??酉??쒓컖????????????????????????????????????????????????

    void OnDrawGizmos()
    {
        if (!showGridGizmos) return;

        for (int i = 0; i < gridCols * gridRows; i++)
        {
            Vector3 pos = SlotToWorld(i);
            bool occupied = (_slotOccupied != null) && _slotOccupied[i];

            Gizmos.color = occupied ? new Color(1f, 0.3f, 0.3f, 0.5f) : gridColor;

            // ?щ’ 留덉빱
            Gizmos.DrawWireCube(pos, new Vector3(0.3f, 0.05f, 0.3f));

            // 移??곸뿭 ?뚮몢由?
            Gizmos.color = new Color(gridColor.r, gridColor.g, gridColor.b, 0.15f);
            Gizmos.DrawWireCube(pos, new Vector3(kanSize, 0.02f, kanSize));
        }
    }
}
