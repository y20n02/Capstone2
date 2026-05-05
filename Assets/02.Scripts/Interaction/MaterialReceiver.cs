using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// Tag component for objects that should receive the selected material result.
    /// The categoryKey must match MaterialSelectController category names such as "목재" or "수막새".
    /// 수막새처럼 옵션마다 메시가 다른 경우 ApplyMeshAndMaterial()로 메시+머티리얼 동시 교체.
    /// </summary>
    public class MaterialReceiver : MonoBehaviour
    {
        [Tooltip("Must match the MaterialSelectController category name. Examples: 목재, 수막새, 창호지.")]
        public string categoryKey = "수막새";

        [Tooltip("If true, applies material to all child renderers. If false, only this object's Renderer is used.")]
        public bool includeChildRenderers = true;

        [Tooltip("Disable if this object should temporarily ignore material selection updates.")]
        public bool acceptUpdates = true;

        public Renderer[] GetTargetRenderers()
        {
            if (includeChildRenderers)
                return GetComponentsInChildren<Renderer>(true);

            Renderer single = GetComponent<Renderer>();
            return single != null ? new[] { single } : System.Array.Empty<Renderer>();
        }

        public MeshFilter[] GetTargetFilters()
        {
            if (includeChildRenderers)
                return GetComponentsInChildren<MeshFilter>(true);

            MeshFilter single = GetComponent<MeshFilter>();
            return single != null ? new[] { single } : System.Array.Empty<MeshFilter>();
        }

        /// <summary>머티리얼만 교체 (목재 / 창호지 등 메시가 동일한 카테고리).</summary>
        public void ApplyMaterial(Material material)
        {
            if (!acceptUpdates || material == null) return;

            foreach (Renderer r in GetTargetRenderers())
            {
                if (r == null) continue;
                r.material = material;
            }
        }

        /// <summary>
        /// 메시 + 머티리얼 동시 교체 (수막새처럼 옵션마다 메시 형태가 다를 때).
        /// mesh가 null이면 메시는 그대로 두고 머티리얼만 교체.
        /// </summary>
        public void ApplyMeshAndMaterial(Mesh mesh, Material material)
        {
            if (!acceptUpdates) return;

            // 메시 교체
            if (mesh != null)
            {
                foreach (MeshFilter f in GetTargetFilters())
                {
                    if (f != null) f.sharedMesh = mesh;
                }
            }

            // 머티리얼 교체
            if (material != null)
            {
                foreach (Renderer r in GetTargetRenderers())
                {
                    if (r != null) r.material = material;
                }
            }
        }
    }
}
