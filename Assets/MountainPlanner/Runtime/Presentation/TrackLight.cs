using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 B2b: the C# twin of Tracks.hlsl's numbers and functions (the tests hold the shader to them). Ski tracks on a
    /// trail's soft snow come from the simulation's passes: three families of skier (short turns, medium turns, big round
    /// turns across the trail, owner 2026-11-29) each cut the trail across into slots of their own width; each slot may hold
    /// one line, more of them the more passes. A line swings in S-turns down the ribbon's rows, each turn its own length and
    /// size. Close up a groove takes the sun by its walls; further off it widens to a pixel with its strength cut to match;
    /// past about a short turn's slot a pixel only the mean (<see cref="Cover"/>) is left, the same numbers near and far (R11).
    /// </summary>
    public static class TrackLight
    {
        /// <summary>Powder's groove (m), a pair's half spacing, a ski's and a board's half width (owner 2026-11-29: much
        /// bolder, a trench in powder).</summary>
        public const float DepthMetres = 0.12f, SkiApart = 0.11f, SkiHalf = 0.07f, BoardHalf = 0.18f;
        /// <summary>How dark a groove's floor is on the sun.</summary>
        public const float Shade = 0.85f;
        /// <summary>A ribbon row's nominal length (m): turn lengths are kept in rows.</summary>
        public const float RowMetres = 6;
        /// <summary>The width a line's shade covers, on average (m): three in four skiers' pairs, one in four boards; a groove's
        /// floor shades 8/15 of its width (q squared across it), a fifth more for the lean of the turns.</summary>
        public const float MeanWidth = (0.75f * 4 * SkiHalf + 0.25f * 2 * BoardHalf) * 0.64f;
        /// <summary>The share of lines that are boards.</summary>
        public const float BoardShare = 0.25f;
        /// <summary>A line's centre jitters this share of its slot either side of the slot's middle.</summary>
        public const float CentreJitter = 0.3f;
        /// <summary>A turn's size is at most this much its swing (0.85 + 0.25).</summary>
        public const float SizeMost = 1.1f;

        /// <summary>The families (short, medium, big round turns): their slot (m), swing least and most (m), turn length least
        /// and most (m), the passes over which a slot's chance rises, and the chance's most.</summary>
        public static readonly float[] Slot = { 3.0f, 4.4f, 9.0f };
        public static readonly float[] SwingLeast = { 0.6f, 1.2f, 3.0f };
        public static readonly float[] SwingMost = { 1.6f, 2.6f, 6.0f };
        public static readonly float[] TurnLeast = { 5.0f, 9.0f, 18.0f };
        public static readonly float[] TurnMost = { 9.0f, 16.0f, 34.0f };
        public static readonly float[] OnPasses = { 25, 30, 12 };
        public static readonly float[] OnMost = { 1.0f, 1.0f, 0.9f };

        /// <summary>The lines give way to the mean between these shares of a short turn's slot a pixel.</summary>
        public const float LinesTo = 0.5f, LinesGone = 1.0f, LinesSlot = 1.4f;

        public static uint Hash(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; }
            return x;
        }

        /// <summary>A line's numbers: the bytes of its two hashes.</summary>
        public static float Byte(uint h, int i) => (((h >> (8 * i)) & 255u) + 0.5f) / 256f;

        /// <summary>A slot's chance of a line in family <paramref name="f"/> at these passes.</summary>
        public static float Chance(int f, float passes) => OnMost[f] * (1 - Mathf.Exp(-passes / OnPasses[f]));

        /// <summary>The share of the snow the lines cover, on average (the far look's).</summary>
        public static float Cover(float passes)
        {
            float c = 0;
            for (int f = 0; f < 3; f++) c += Chance(f, passes) / Slot[f];
            return Mathf.Clamp01(c * MeanWidth);
        }

        static void Groove(float d, float hw, float strength, ref float depth, ref float slope)
        {
            float t = d / hw;
            if (Mathf.Abs(t) < 1)
            {
                float q = 1 - t * t;
                depth += strength * q * q;
                slope += strength * 4 * t * q / hw;
            }
        }

        /// <summary>TrackLinesAt: the slope across (m a metre, the normal's), the shade on the sun (0-1) and the cover at an
        /// offset <paramref name="u"/> across, <paramref name="rows"/> down (<paramref name="rateRows"/> a metre), as the shader.</summary>
        public static (float slope, float shade, float cover) LinesAt(float u, float rows, float rateRows, float passes, float linePasses,
                                                                     float px, uint seed, bool lines)
        {
            float cover = Cover(passes);
            float meanShade = cover * Shade;
            float lineW = lines ? 1 - Smooth(LinesTo, LinesGone, px / LinesSlot) : 0;
            float shade = meanShade * (1 - lineW), slopeOut = 0;
            if (lineW <= 0.001f) return (0, shade, cover);
            float depthSum = 0, slopeSum = 0;
            float near = 1 - Smooth(0.6f, 1.2f, px / SkiHalf);
            unchecked
            {
                for (int f = 0; f < 3; f++)
                {
                    float on = Chance(f, linePasses);
                    int k0 = Mathf.FloorToInt(u / Slot[f]);
                    for (int j = -1; j <= 1; j++)
                    {
                        int k = k0 + j;
                        uint h = Hash(seed * 8u + (uint)f + (uint)(k + 65536) * 0x27d4eb2du);
                        float lineOn = Mathf.Clamp01((on - Byte(h, 0)) / 0.08f + 0.5f);
                        float swing = Mathf.Lerp(SwingLeast[f], SwingMost[f], Byte(h, 1));
                        float centre = (k + 0.5f + (Byte(h, 2) - 0.5f) * 2 * CentreJitter) * Slot[f];
                        if (lineOn <= 0 || Mathf.Abs(u - centre) >= SizeMost * swing + 3 * (BoardHalf + 0.75f * px)) continue;
                        uint h2 = Hash(h ^ 0x9e3779b9u);
                        bool board = Byte(h, 3) < BoardShare;
                        float turnMetres = Mathf.Lerp(TurnLeast[f], TurnMost[f], Byte(h2, 0));
                        float c = RowMetres / turnMetres;
                        float r5 = Byte(h2, 1), r6 = Byte(h2, 2), r7 = Byte(h2, 3);
                        float a1 = rows * c * 0.31f + r6 * 9;
                        float phase = (rows * c + r5 + 0.22f * Mathf.Sin(a1) + 0.10f * Mathf.Sin(rows * c * 0.77f + r7 * 5)) * 6.2831853f;
                        float dPhase = c * rateRows * 6.2831853f;
                        float size = swing * (0.85f + 0.25f * Mathf.Sin(rows * c * 0.43f + r5 * 17));
                        float x = centre + size * Mathf.Sin(phase);
                        float lean = size * Mathf.Cos(phase) * dPhase;
                        float stretch = 1 / Mathf.Sqrt(1 + lean * lean);
                        float d = (u - x) * stretch;
                        float depth = 0, slope = 0;
                        if (board || px > SkiApart)
                        {
                            float hw = board ? BoardHalf : SkiApart + SkiHalf;
                            float width = board ? 2 * BoardHalf : 4 * SkiHalf;
                            float hwE = Mathf.Max(hw, 0.75f * px);
                            Groove(d, hwE, Mathf.Min(width / (2 * hwE), 1), ref depth, ref slope);
                        }
                        else
                        {
                            float hwE = Mathf.Max(SkiHalf, 0.75f * px);
                            float s = SkiHalf / hwE;
                            Groove(d - SkiApart, hwE, s, ref depth, ref slope);
                            Groove(d + SkiApart, hwE, s, ref depth, ref slope);
                        }
                        depthSum += depth * lineOn;
                        slopeSum += slope * stretch * lineOn;
                    }
                }
            }
            slopeOut = slopeSum * DepthMetres * near * lineW;
            shade += Mathf.Clamp01(depthSum) * Shade * (1 - 0.6f * near) * lineW;
            return (slopeOut, shade, cover);
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }
}
