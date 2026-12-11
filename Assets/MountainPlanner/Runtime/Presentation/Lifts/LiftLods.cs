using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// One LODGroup for a thing built from two lift assets (a fan gun's head on its mount, task 4.33; a groomer's winch on
    /// its body, build 4), so the whole of it switches detail together at the distances the first asset's import set.
    /// </summary>
    public static class LiftLods
    {
        /// <summary>
        /// Hands <paramref name="part"/>'s renderers to <paramref name="into"/>'s LODGroup level by level (a part with
        /// fewer levels gives its last to the rest) and removes the part's own group. The part's group goes first: a
        /// renderer handed to a second group while its first still holds it is let go when the first is destroyed, and
        /// then draws at every distance (every level at once, owner 2026-11-30). Nothing changes where either has no group.
        /// </summary>
        public static void Merge(GameObject into, GameObject part)
        {
            var group = into != null ? into.GetComponent<LODGroup>() : null;
            var from = part != null ? part.GetComponent<LODGroup>() : null;
            var extra = from != null ? from.GetLODs() : null;
            if (from != null) Object.DestroyImmediate(from);
            if (group == null || extra == null) return;
            var lods = group.GetLODs();
            for (int i = 0; i < lods.Length && extra.Length > 0; i++)
            {
                var more = extra[Mathf.Min(i, extra.Length - 1)].renderers;
                var all = new Renderer[lods[i].renderers.Length + more.Length];
                lods[i].renderers.CopyTo(all, 0);
                more.CopyTo(all, lods[i].renderers.Length);
                lods[i].renderers = all;
            }
            group.SetLODs(lods);
        }
    }
}
