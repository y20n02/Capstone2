using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// Tag component for objects that should receive the selected material result.
    /// The categoryKey must match MaterialSelectController category names such as "목재" or "수막새".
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

        public void ApplyMaterial(Material material)
        {
            if (!acceptUpdates || material == null) return;

            Renderer[] renderers = GetTargetRenderers();
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) continue;
                renderer.material = material;
            }
        }
    }
}
