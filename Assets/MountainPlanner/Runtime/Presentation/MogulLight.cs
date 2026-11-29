using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 B2a: the C# twin of Moguls.hlsl's numbers and functions (the tests hold the shader to them). A mogul field
    /// on a trail is the simulation's mogul amount (0-1, SN-17 v4) shown as bumps <see cref="HeightMetres"/> tall at the
    /// ribbon's spacing, each mogul growing from its own birth (<see cref="Born"/>); each takes the sun with its own slopes and
    /// shade (<see cref="SunShadow"/> against the baked horizons, <see cref="MogulRelief"/>), no other shade on its troughs
    /// (owner 2026-11-27, plan v10 batch 5); once a mogul is a few pixels, the tile's mean light (<see cref="MogulRelief.Far"/>)
    /// takes over.
    /// </summary>
    public static class MogulLight
    {
        /// <summary>A mature field's height crest to trough (m) by the pitch along the trail (a fraction), between the points
        /// in a line and held past the last (plan v9 decision 2, p4-08-findings MR1: real fields 0.15-0.3 m at 25 %, 0.5-0.8 m
        /// at 45 %, 0.9-1.4 m at 80 %): none at 20 %, so no flat bench or runout gets bumps.</summary>
        public static readonly float[] HeightPitches = { 0.20f, 0.25f, 0.35f, 0.45f, 0.60f, 0.80f, 1.00f };
        public static readonly float[] Heights = { 0.0f, 0.2f, 0.4f, 0.65f, 0.9f, 1.15f, 1.25f };
        /// <summary>The field's amount by which its last mogul has started, and how much more each takes to reach its full
        /// height (MR6: a young field is its first-born moguls; the rest fill in to the rows as it grows). The births crowd
        /// toward the start (BirthLast × a hash squared), so a few per cent of a field already shows scattered piles (gate run
        /// 1: births spread evenly to 0.7 drew nothing at 4 %); each over a ramp of 0.15 (gate run 3: 0.08 drew plates).</summary>
        public const float BirthLast = 0.6f, BirthRamp = 0.15f;
        /// <summary>The shade's soft edge (in the sun's tangent either side of the horizon's).</summary>
        public const float ShadowSoft = 0.04f;
        /// <summary>Moguls a pixel at which the far tone starts and has taken over.</summary>
        public const float FarFrom = 0.15f, FarTo = 0.35f;
        /// <summary>Parallax (High and Ultra) in <see cref="ParallaxStepsMin"/>-<see cref="ParallaxStepsMax"/> steps, more the
        /// lower the eye looks (plan v10 review P10).</summary>
        public const int ParallaxStepsMin = 4, ParallaxStepsMax = 10;
        /// <summary>Plan v11 M3: parallax runs wherever it moves the picture this many pixels or more (fading in from half that):
        /// under half a pixel it can't be seen, so it never slides in a band as the camera's distance changes.</summary>
        public const float ParallaxPixels = 1.5f;

        /// <summary>Plan v11 (owner 2026-11-27: "clip every mogul that isn't able to fully fit so provide a more normal looking
        /// smoothing into surround terrain"): a mogul is kept only where its whole footprint (<see cref="FitShare"/> of its
        /// bump's radius across, its 10 % contour) and a smooth strip <see cref="EdgeStrip"/> m wide fit inside the painted
        /// trail, judged at its centre; the moguls nearest an edge are lower, <see cref="EdgeLow"/> of full there, full a
        /// mogul's spacing further in (real fields thin out where fewer skiers turn).</summary>
        public const float EdgeStrip = 1, EdgeLow = 0.6f, FitShare = 0.8f;
        /// <summary>Keeping a mogul goes from none to whole over this much of its centre's distance to the edge (m) either side,
        /// so the field's edge never aliases.</summary>
        public const float FitSoft = 0.3f;

        /// <summary>A mogul's footprint across (m) at row spacing <paramref name="rowSpacing"/> and width <paramref name="size"/>.</summary>
        public static float FitRadius(float rowSpacing, float size) =>
            FitShare * MogulRelief.Radius * MogulRelief.Neighbour * MogulRelief.Stretch * size * rowSpacing;

        /// <summary>How much of a mogul is drawn by its centre's distance to the painted edge (m): 0 where it doesn't fit, else
        /// <see cref="EdgeLow"/> rising to 1 a mogul's spacing in.</summary>
        public static float Fit(float edgeAtCentre, float rowSpacing, float size)
        {
            float need = FitRadius(rowSpacing, size) + EdgeStrip;
            float keep = Smooth(need - FitSoft, need + FitSoft, edgeAtCentre);
            return keep * Mathf.Lerp(EdgeLow, 1, Mathf.Clamp01((edgeAtCentre - need) / (MogulRelief.Neighbour * rowSpacing)));
        }

        /// <summary>A mature field's height (m) on a pitch along the trail (a fraction).</summary>
        public static float FullHeight(float pitch)
        {
            if (pitch <= HeightPitches[0]) return Heights[0];
            for (int i = 1; i < HeightPitches.Length; i++)
                if (pitch < HeightPitches[i])
                    return Mathf.Lerp(Heights[i - 1], Heights[i], (pitch - HeightPitches[i - 1]) / (HeightPitches[i] - HeightPitches[i - 1]));
            return Heights[Heights.Length - 1];
        }

        /// <summary>A field's height (m) for the simulation's amount (0-1) on a pitch along the trail: √ the amount, so a young
        /// field shows (a tenth of full is a third of the height).</summary>
        public static float HeightMetres(float amount, float pitch) => FullHeight(pitch) * Mathf.Sqrt(Mathf.Clamp01(amount));

        /// <summary>How far a mogul born at <paramref name="birth"/> has grown in a field of this amount (0-1).</summary>
        public static float Born(float amount, float birth) => Smooth(birth, birth + BirthRamp, amount);

        /// <summary>The share of the tile's moguls grown in a field of this amount (births BirthLast × a hash squared): what
        /// the far look scales by.</summary>
        public static float BornShare(float amount) => Mathf.Sqrt(Mathf.Clamp01((amount - 0.5f * BirthRamp) / BirthLast));

        /// <summary>How much of the sun a point keeps: the sun's tangent over the ground against the horizon's (unit height,
        /// MogulRelief) × the height ratio H ÷ S, with a soft edge.</summary>
        public static float SunShadow(float tanSun, float horizonUnit, float ratio) => SunShadow(tanSun, horizonUnit, ratio, ShadowSoft);

        /// <summary>The same with its own soft edge (the shader widens it with the moguls a pixel, plan v10 review P3, so a far
        /// field's shade edges don't shimmer).</summary>
        public static float SunShadow(float tanSun, float horizonUnit, float ratio, float soft) =>
            tanSun <= 0 ? 0 : Smooth(-soft, soft, tanSun - horizonUnit * ratio);

        /// <summary>The shade edge's softness at this height ratio and moguls a pixel (P3): the horizon's change over a pixel.</summary>
        public static float ShadowSoftAt(float ratio, float mogulsPerPixel) => Mathf.Max(ShadowSoft, 2 * ratio * mogulsPerPixel);

        /// <summary>How much of the near look a pixel takes at this many moguls a pixel (the rest the far tone).</summary>
        public static float NearShare(float mogulsPerPixel) => 1 - Smooth(FarFrom, FarTo, mogulsPerPixel);

        public static float Smooth(float e0, float e1, float v)
        {
            float t = Mathf.Clamp01((v - e0) / (e1 - e0));
            return t * t * (3 - 2 * t);
        }
    }
}
