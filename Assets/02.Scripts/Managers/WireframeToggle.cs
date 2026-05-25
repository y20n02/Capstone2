using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// 와이어프레임 블루프린트 토글
/// 버튼 OnClick에 ToggleWireframe() 연결
/// </summary>
public class WireframeToggle : MonoBehaviour
{
    [Header("와이어프레임 적용할 루트 오브젝트")]
    public GameObject[] targetRoots;

    [Header("와이어프레임 셰이더")]
    public Material wireframeMaterial;

    private bool isWireframe = false;

    // 원본 머티리얼 저장
    private Dictionary<Renderer, Material[]> originalMaterials = new Dictionary<Renderer, Material[]>();

    void Start()
    {
        // 원본 머티리얼 미리 저장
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
                    // 슬롯 수만큼 와이어프레임 머티리얼로 교체
                    var wireMats = new Material[r.materials.Length];
                    for (int i = 0; i < wireMats.Length; i++)
                        wireMats[i] = wireframeMaterial;
                    r.materials = wireMats;
                }
                else
                {
                    // 원본 복원
                    if (originalMaterials.ContainsKey(r))
                        r.materials = originalMaterials[r];
                }
            }
        }
    }
}
