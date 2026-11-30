using System;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 PR C-a (plan C1, the owner's A3-1): the C# twin of SnowEdge.hlsl. Deep snow smooths the earth (its top is
    /// the earth averaged over about 7 m plus the depth, a bump taller than the snow poking through bare), and the snow ends
    /// on a wandering line with a rounded bank inside it. <see cref="SnowCursor.LiftAt"/> takes it, so the cursor, the
    /// skiers and the camera stand on the snow as drawn. The geometry's two noise octaves only (the pixel's third is the
    /// line's fine raggedness, not its height).
    /// </summary>
    public static class SnowEdge
    {
        public const float AheadMetres = 12, At = 0.12f, Wander = 0.10f;
        public const float BankPerDepth = 1.2f, BankLeast = 0.4f, BankMost = 1.6f, LipMetres = 0.3f, EvenFrom = 0.9f, DepthLeast = 0.05f, DepthFull = 0.20f;
        public const float ThinAt = 0.02f, ThinWander = 1.6f, ThinLayer = 0.07f;
        public const float NoiseCoarse = 3.0f, NoiseMid = 1.2f;
        public const float FillLeast = 0.10f, FillFull = 0.60f, FillMost = 1.5f, FillTapNear = 0.5f, FillTapFar = 2.5f;

        static readonly int ParamsId = Shader.PropertyToID("_SnowEdgeParams");

        /// <summary>The edges and smoothing show (<c>-snowedges off</c> draws the snow as before, for the review's A/B).</summary>
        public static bool On { get; private set; } = true;

        /// <summary>Switches the edges and smoothing, in the shader and its twin.</summary>
        public static void SetOn(bool on)
        {
            On = on;
            Push();
        }

        /// <summary>Sets the shader's switch (SurfaceStates calls it as the snow's globals go up).</summary>
        public static void Push() => Shader.SetGlobalVector(ParamsId, new Vector4(On ? 1 : 0, 0, 0, 0));

        public static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = ((uint)x * 0x8DA6B343u) ^ ((uint)y * 0xD8163841u) ^ 0x5BD1E995u;
                h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
                h = (h ^ (h >> 12)) * 0x297A2D39u;
                return (h >> 8) / 16777215f;
            }
        }

        public static float Value(float px, float py)
        {
            int i = Mathf.FloorToInt(px), j = Mathf.FloorToInt(py);
            float fx = px - i, fy = py - j;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(i, j), Hash(i + 1, j), fx), Mathf.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), fx), fy);
        }

        /// <summary>The edge's wander at local x, z (−0.5 to 0.5), the geometry's two octaves.</summary>
        public static float Noise(float x, float z) =>
            Value(x / NoiseCoarse, z / NoiseCoarse) * 0.6f + Value(x / NoiseMid + 17.3f, z / NoiseMid + 17.3f) * 0.4f - 0.5f;

        /// <summary>
        /// The lift as the edge draws it from the lift, its slope's length, the depth the taper heads for (<paramref name="p"/>:
        /// the 8 m curve <see cref="AheadMetres"/> up the slope) and the noise: 0 outside the line, a short lip and a rounded
        /// bank up to that depth inside, the lift itself on even snow and on the trails.
        /// </summary>
        public static float Shown(float lift, float slopeLength, float p, float noise, float trail, out float into)
        {
            p = Mathf.Max(p, lift);
            float u = lift / Mathf.Max(p, 1e-4f);
            float intoDeep = Mathf.Clamp((u - (At + 2 * Wander * noise)) * p / Mathf.Max(slopeLength, 1e-3f), -50, 50);
            float w = Mathf.Clamp(p * BankPerDepth, BankLeast, BankMost);
            float t = Mathf.Clamp01(intoDeep / w);
            float bank = p * t * t * (3 - 2 * t);
            float lip = lift * Mathf.Clamp01(intoDeep / LipMetres);
            float fadeDeep = 1 - Smoothstep(EvenFrom, 1.0f, u);
            float edgeDeep = Mathf.Lerp(lift, intoDeep > 0 ? Mathf.Max(lip, bank) : 0, fadeDeep);
            float intoThin = Mathf.Clamp((lift - ThinAt * (1 + ThinWander * noise)) / Mathf.Max(slopeLength, 2e-3f), -50, 50);
            float edgeThin = intoThin > 0 ? Mathf.Max(lift, ThinLayer * Mathf.Clamp01(intoThin / LipMetres)) : 0;
            float strong = Smoothstep(DepthLeast, DepthFull, p);
            into = Mathf.Lerp(intoThin, Mathf.Lerp(intoDeep, 50, trail), strong);
            return Mathf.Lerp(edgeThin, Mathf.Lerp(edgeDeep, lift, trail), strong);
        }

        /// <summary>
        /// The smoothing's fill at local x, z (metres added to the lift; negative over a bump) from the earth's heights there:
        /// the 4 × 4 box of two-sample means the shader reads (1 m samples), less the earth at the point, × how far the
        /// depth holds the smoothing. 0 on the trails.
        /// </summary>
        public static float Fill(Func<float, float, float> earth, float x, float z, float lift, float trail)
        {
            if (earth == null || lift <= 0) return 0;
            float w = Smoothstep(FillLeast, FillFull, lift) * (1 - trail);
            if (w <= 0) return 0;
            float h = earth(x, z);
            if (float.IsNaN(h)) return 0;
            float sum = 0;
            int n = 0;
            for (int j = 0; j < 4; j++)
                for (int k = 0; k < 4; k++)
                {
                    float v = earth(x + Tap(k), z + Tap(j));
                    if (float.IsNaN(v)) continue;
                    sum += v;
                    n++;
                }
            if (n == 0) return 0;
            return Mathf.Clamp(sum / n - h, -lift, Mathf.Min(lift, FillMost)) * w;
        }

        static float Tap(int k) => k == 0 ? -FillTapFar : k == 1 ? -FillTapNear : k == 2 ? FillTapNear : FillTapFar;

        /// <summary>The whole drawn lift from the lift, its slope's length, the depth ahead, the trail's share and the fill.</summary>
        public static float Drawn(float lift, float slopeLength, float ahead, float trail, float fill, float x, float z)
        {
            if (!On) return lift;
            float shown = Shown(lift, slopeLength, ahead, Noise(x, z), trail, out _);
            return shown > 0 ? Mathf.Max(0, shown + fill) : 0;
        }

        public static float Smoothstep(float a, float b, float v)
        {
            float t = Mathf.Clamp01((v - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }
}
