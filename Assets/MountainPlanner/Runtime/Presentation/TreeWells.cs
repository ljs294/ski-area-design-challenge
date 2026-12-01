using MountainPlanner.Domain.Cover;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 PR C-b (plan C3, the owner's A3-1): the C# twin of TreeWells.hlsl. The snow sinks into a bowl round each tree
    /// near the camera, deepest at the trunk and as wide as the crown (a broadleaf tree's half as strong): a full well takes
    /// <see cref="Share"/> of the snow, at most <see cref="Most"/> metres, and none from a dusting. Drawn only: the cursor,
    /// camera and skiers stand on the snow without its wells (a few metres round a trunk).
    /// </summary>
    public static class TreeWells
    {
        public const float Share = 0.6f, Most = 1.5f, Least = 0.10f, Full = 0.30f, Fade = 0.125f, Shade = 0.5f;
        public const float RadiusLeast = 0.8f, RadiusMost = 4.5f, BroadleafStrength = 0.5f, Floor = 0.3f;
        /// <summary>The owner's tycoon read (2026-11-30): a full well is at least this deep (m), its floor keeping <see cref="Keep"/>,
        /// and its snow takes a cool tint, <see cref="Tint"/> at the trunk.</summary>
        public const float LeastDepth = 0.4f;
        /// <summary>The krummholz models' prefab names start so (no wells).</summary>
        public const string KrummholzPrefab = "krummholz";
        /// <summary>A well's floor keeps this much snow (m): gate 7's wells down to the earth were black pits.</summary>
        public const float Keep = 0.10f;
        public static readonly Vector3 Tint = new Vector3(0.50f, 0.58f, 0.78f);
        /// <summary>The walls' slope is taken this far either side of a pixel (m).</summary>
        public const float Step = 0.25f;
        /// <summary>The well map: <see cref="Texels"/> of <see cref="TexelMetres"/> over a window <see cref="WindowMetres"/>
        /// across, centred <see cref="AheadMetres"/> ahead of the camera and moved in <see cref="StepMetres"/> steps.</summary>
        public const float TexelMetres = 0.5f, WindowMetres = 256, StepMetres = 32, AheadMetres = 64;
        public const int Texels = 512;

        public static readonly int MapId = Shader.PropertyToID("_TreeWellMap"), RectId = Shader.PropertyToID("_TreeWellRect");

        /// <summary>The wells show (<c>-treewells off</c> draws the snow without them, for the review's A/B).</summary>
        public static bool On { get; private set; } = true;

        public static void SetOn(bool on) => On = on;

        /// <summary>Review runs only (<c>-wellsdebug</c>): the shell shows the well map in red and each re-splat logs its window.</summary>
        public static bool Debug;

        /// <summary>A prototype's well strength: 1 a conifer, <see cref="BroadleafStrength"/> a broadleaf model (task 4.27's table),
        /// 0 krummholz (findings A3-2: the treeline's mats and cushions lie under the snow, and a well would dig them out).</summary>
        public static float Strength(string prefab)
        {
            if (prefab.StartsWith(KrummholzPrefab, System.StringComparison.Ordinal)) return 0;
            foreach (var (model, _) in ForestPlacement.BroadleafCrowns)
                if (prefab.StartsWith(model, System.StringComparison.Ordinal)) return BroadleafStrength;
            return 1;
        }

        /// <summary>The well at <paramref name="d"/> metres from a trunk whose well reaches <paramref name="radius"/> (clamped).</summary>
        public static float Profile(float d, float radius, float strength)
        {
            float r = Mathf.Clamp(radius, RadiusLeast, RadiusMost);
            float u = d / r;
            if (u >= 1) return 0;
            float t = Mathf.Clamp01((u - 1) / (Floor - 1));   // smoothstep(1, Floor, u), as the compute
            return strength * t * t * (3 - 2 * t);
        }

        /// <summary>How deep a full well is in snow lifted <paramref name="lift"/> metres.</summary>
        public static float Depth(float lift) => Mathf.Min(Mathf.Min(Mathf.Max(Share * lift, LeastDepth), Most), Mathf.Max(lift - Keep, 0)) * Smoothstep(Least, Full, lift);

        /// <summary>The lift lowered by a well holding the point <paramref name="well"/> (0-1).</summary>
        public static float Lowered(float lift, float well) => lift <= 0 ? lift : Mathf.Max(0, lift - Depth(lift) * well);

        /// <summary>The window's south-west corner for a focus point: whole steps, so small moves keep the map.</summary>
        public static Vector2 WindowWest(Vector2 focus) =>
            new Vector2(Mathf.Round(focus.x / StepMetres) * StepMetres - WindowMetres / 2, Mathf.Round(focus.y / StepMetres) * StepMetres - WindowMetres / 2);

        static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }
}
