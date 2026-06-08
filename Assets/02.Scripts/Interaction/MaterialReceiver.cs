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

        [Tooltip("이름에 이 키워드 중 하나라도 포함된 GameObject(또는 그 부모 체인)의 Renderer/MeshFilter는 머티리얼 적용에서 제외. " +
                 "예: 'Hammer'를 넣으면 망치 메시는 목재 선택에 영향받지 않음.")]
        public string[] excludeNameKeywords;

        public Renderer[] GetTargetRenderers()
        {
            Renderer[] all;
            if (includeChildRenderers)
                all = GetComponentsInChildren<Renderer>(true);
            else
            {
                Renderer single = GetComponent<Renderer>();
                all = single != null ? new[] { single } : System.Array.Empty<Renderer>();
            }
            return FilterExcluded(all, r => r != null ? r.transform : null);
        }

        public MeshFilter[] GetTargetFilters()
        {
            MeshFilter[] all;
            if (includeChildRenderers)
                all = GetComponentsInChildren<MeshFilter>(true);
            else
            {
                MeshFilter single = GetComponent<MeshFilter>();
                all = single != null ? new[] { single } : System.Array.Empty<MeshFilter>();
            }
            return FilterExcluded(all, f => f != null ? f.transform : null);
        }

        T[] FilterExcluded<T>(T[] all, System.Func<T, Transform> getTransform) where T : class
        {
            if (excludeNameKeywords == null || excludeNameKeywords.Length == 0) return all;
            var list = new System.Collections.Generic.List<T>(all.Length);
            foreach (var item in all)
            {
                if (item == null) continue;
                Transform t = getTransform(item);
                if (t == null || !IsExcluded(t)) list.Add(item);
            }
            return list.ToArray();
        }

        bool IsExcluded(Transform t)
        {
            Transform cur = t;
            while (cur != null && cur != transform)
            {
                foreach (var kw in excludeNameKeywords)
                {
                    if (string.IsNullOrEmpty(kw)) continue;
                    if (cur.name.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                cur = cur.parent;
            }
            return false;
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
