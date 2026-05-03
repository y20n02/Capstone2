using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// ??댁뼱?꾨젅??釉붾（?꾨┛???좉?
/// 踰꾪듉 OnClick??ToggleWireframe() ?곌껐
/// </summary>
public class WireframeToggle : MonoBehaviour
{
    [Header("??댁뼱?꾨젅???곸슜??猷⑦듃 ?ㅻ툕?앺듃")]
    public GameObject[] targetRoots;

    [Header("Inspector")]
    public Material wireframeMaterial;

    private bool isWireframe = false;

    // ?먮낯 癒명떚由ъ뼹 ???
    private Dictionary<Renderer, Material[]> originalMaterials = new Dictionary<Renderer, Material[]>();

    void Start()
    {
        // ?먮낯 癒명떚由ъ뼹 誘몃━ ???
        foreach (var root in targetRoots)
        {
            if (root == null) continue;
            var renderers = root.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
                originalMaterials[r] = r.materials;
        }
    }

    public void ToggleWireframe()
    {
        isWireframe = !isWireframe;

        foreach (var root in targetRoots)
        {
            if (root == null) continue;
            var renderers = root.GetComponentsInChildren<Renderer>();

            foreach (var r in renderers)
            {
                if (isWireframe)
                {
                    // ?щ’ ?섎쭔????댁뼱?꾨젅??癒명떚由ъ뼹濡?援먯껜
                    var wireMats = new Material[r.materials.Length];
                    for (int i = 0; i < wireMats.Length; i++)
                        wireMats[i] = wireframeMaterial;
                    r.materials = wireMats;
                }
                else
                {
                    // ?먮낯 蹂듭썝
                    if (originalMaterials.ContainsKey(r))
                        r.materials = originalMaterials[r];
                }
            }
        }
    }
}
