#ifndef MP_MOGULS_INCLUDED
#define MP_MOGULS_INCLUDED

// Task 4.08 B2a (owner 2026-11-26: moguls "readable from far out but also look great zoomed in"; plan v9): the moguls on a
// trail. The tile is MogulRelief.cs's (baked at load: 16 lanes of skiers' turns, a mogul every second row of each), laid down
// the trail's ribbon (TrailSurface: the rows counted down the trail, a turn each, by the pitch, the lanes counted across it and
// the trail's seed, which starts the tile at the trail's own place); its numbers and functions are MogulLight.cs's
// twins. Near the camera each mogul grows from its own birth, has its slopes, its own shade from the baked horizons and,
// at High, parallax; past a few pixels a mogul the tile's mean light (with its shade) takes over. No other shade on the
// troughs (owner 2026-11-27, plan v10 batch 5: "the no shade one looks good").

TEXTURE2D(_MogulRelief); SAMPLER(sampler_MogulRelief);   // height (1 the median crest), slopes per mogul across and down
TEXTURE2D(_MogulBirth);                                   // the field's amount each mogul starts to grow at; plan v11: the step to its centre (lanes, rows), its width
TEXTURE2D(_MogulHorizon0);                                // horizon tangents at unit height ÷ MogulHorizonScale, 0-3 (45° steps from across)
TEXTURE2D(_MogulHorizon1);                                // and 4-7
TEXTURE2D(_MogulFar); SAMPLER(sampler_MogulFar);         // the mean sun light over flat snow's, by sun height (u) and direction (v)
float4 _MogulParams;                                      // x 1 once baked, y parallax (1 at High and Ultra), z -mogulsdebug (dev), w the tile's tallest horizon (unit height)

static const float MogulTileMoguls = 16;         // MogulRelief.Moguls
static const float MogulAspect = 0.9;            // MogulRelief.Aspect (a lane over a row's spacing)
static const float MogulHorizonScale = 4;        // MogulRelief.HorizonScale
static const float4 MogulFarRatios = float4(0.04, 0.10, 0.20, 0.42);   // MogulRelief.FarRatios
static const float MogulHeightPitches[7] = { 0.20, 0.25, 0.35, 0.45, 0.60, 0.80, 1.00 };   // MogulLight.HeightPitches
static const float MogulHeights[7] = { 0.0, 0.2, 0.4, 0.65, 0.9, 1.15, 1.25 };             // MogulLight.Heights (m)
static const float MogulBirthLast = 0.6;         // MogulLight.BirthLast
static const float MogulBirthRamp = 0.15;        // MogulLight.BirthRamp
static const float MogulShadowSoft = 0.04;       // MogulLight.ShadowSoft
static const float MogulFarFrom = 0.15;          // MogulLight.FarFrom (moguls a pixel)
static const float MogulFarTo = 0.35;            // MogulLight.FarTo
static const float MogulParallaxStepsMin = 4;    // MogulLight.ParallaxStepsMin
static const float MogulParallaxStepsMax = 10;   // MogulLight.ParallaxStepsMax
static const float MogulNeighbour = 1.3459;      // MogulRelief.Neighbour (the nearest moguls' distance in rows)
static const float MogulParallaxPixels = 1.5;    // MogulLight.ParallaxPixels
static const float MogulEdgeStrip = 1;           // MogulLight.EdgeStrip (m)
static const float MogulEdgeLow = 0.6;           // MogulLight.EdgeLow
static const float MogulFitSoft = 0.3;           // MogulLight.FitSoft (m)
static const float MogulFitAcross = 0.8 * 0.6 * 1.3459 * 1.1;   // MogulLight.FitShare × MogulRelief.Radius × Neighbour × Stretch

// A mature field's height (m) on a pitch along the trail. C# twin: MogulLight.FullHeight.
float MogulFullHeight(float pitch)
{
    float h = MogulHeights[6];
    [unroll] for (int i = 6; i >= 1; i--)
        if (pitch < MogulHeightPitches[i])
            h = lerp(MogulHeights[i - 1], MogulHeights[i], saturate((pitch - MogulHeightPitches[i - 1]) / (MogulHeightPitches[i] - MogulHeightPitches[i - 1])));
    return h;
}

// A field's height (m): √ the simulation's amount, so a young field shows. C# twin: MogulLight.HeightMetres.
float MogulHeightMetres(float amount, float pitch)
{
    return MogulFullHeight(pitch) * sqrt(saturate(amount));
}

// How much of a mogul is drawn by its centre's distance to the painted edge (m), at row spacing S and its width (plan v11:
// "clip every mogul that isn't able to fully fit"). C# twin: MogulLight.Fit.
float MogulFit(float edgeAtCentre, float S, float size)
{
    float need = MogulFitAcross * size * S + MogulEdgeStrip;
    float keep = smoothstep(need - MogulFitSoft, need + MogulFitSoft, edgeAtCentre);
    return keep * lerp(MogulEdgeLow, 1, saturate((edgeAtCentre - need) / (MogulNeighbour * S)));
}

// How far a mogul born at `birth` has grown. C# twin: MogulLight.Born.
float MogulBorn(float amount, float birth)
{
    return smoothstep(birth, birth + MogulBirthRamp, amount);
}

// The share of the tile's moguls grown. C# twin: MogulLight.BornShare.
float MogulBornShare(float amount)
{
    return sqrt(saturate((amount - 0.5 * MogulBirthRamp) / MogulBirthLast));
}

// How much of the sun a point keeps, its shade edge `soft` wide. C# twin: MogulLight.SunShadow.
float MogulSunShadow(float tanSun, float horizonUnit, float ratio, float soft)
{
    return tanSun <= 0 ? 0 : smoothstep(-soft, soft, tanSun - horizonUnit * ratio);
}

// The shade edge's softness at this ratio and moguls a pixel (plan v10 review P3: no shimmer). C# twin: MogulLight.ShadowSoftAt.
float MogulShadowSoftAt(float ratio, float mogulsPerPixel)
{
    return max(MogulShadowSoft, 2 * ratio * mogulsPerPixel);
}

// The horizon's tangent at unit height toward an azimuth (radians in the tile, from across toward down), between the two
// nearest of the 8 baked directions. C# twin: MogulRelief.HorizonToward.
float MogulHorizon(float2 uv, float2 dx, float2 dy, float azimuth)
{
    float k = azimuth / 0.78539816;
    k -= 8 * floor(k / 8);
    float k0 = floor(k), f = k - k0, k1 = k0 + 1 > 7.5 ? 0 : k0 + 1;
    float4 i = float4(0, 1, 2, 3);
    float4 w0 = (1 - f) * (i == k0) + f * (i == k1);
    float4 w1 = (1 - f) * (i + 4 == k0) + f * (i + 4 == k1);
    float4 h0 = SAMPLE_TEXTURE2D_GRAD(_MogulHorizon0, sampler_MogulRelief, uv, dx, dy);
    float4 h1 = SAMPLE_TEXTURE2D_GRAD(_MogulHorizon1, sampler_MogulRelief, uv, dx, dy);
    return (dot(h0, w0) + dot(h1, w1)) * MogulHorizonScale;
}

// The tile's mean sun light over flat snow's for a sun at this tangent over the ground and azimuth in the tile, at this
// height ratio (between the baked ones).
float MogulFarTone(float tanSun, float azimuth, float ratio)
{
    float u = atan(max(tanSun, 0)) / 1.5707963, v = azimuth / 6.2831853;
    float4 t = SAMPLE_TEXTURE2D_LOD(_MogulFar, sampler_MogulFar, float2(u, v), 0);
    float r = clamp(ratio, MogulFarRatios.x, MogulFarRatios.w);
    float a = r < MogulFarRatios.y ? lerp(t.x, t.y, (r - MogulFarRatios.x) / (MogulFarRatios.y - MogulFarRatios.x))
            : r < MogulFarRatios.z ? lerp(t.y, t.z, (r - MogulFarRatios.y) / (MogulFarRatios.z - MogulFarRatios.y))
            : lerp(t.z, t.w, (r - MogulFarRatios.z) / (MogulFarRatios.w - MogulFarRatios.z));
    // Under the smallest baked ratio, toward flat snow's light.
    return ratio < MogulFarRatios.x ? lerp(1, a, ratio / MogulFarRatios.x) : a;
}

// Steep parallax: where a ray into the tile from `uv` (moving `perDepth` in uv a metre down) first meets the relief, the
// relief H metres from the median crest to the trough with the crests on the ground (the few taller held to it), in
// `steps` steps (more the lower the eye looks: plan v10 review P10, no layering at a skier's eye).
float2 MogulParallax(float2 uv, float2 perDepth, float H, float2 dx, float2 dy, float steps)
{
    float prevGap = -(1 - min(SAMPLE_TEXTURE2D_GRAD(_MogulRelief, sampler_MogulRelief, uv, dx, dy).r, 1)) * H;
    float2 prevUV = uv;
    [loop] for (float s = 1; s <= steps; s++)
    {
        float depth = H * s / steps;
        float2 at = uv + perDepth * depth;
        float below = (1 - min(SAMPLE_TEXTURE2D_GRAD(_MogulRelief, sampler_MogulRelief, at, dx, dy).r, 1)) * H;   // the relief's depth here
        float gap = depth - below;
        if (gap >= 0)
        {
            float t = -prevGap / max(gap - prevGap, 1e-4);
            return lerp(prevUV, at, t);
        }
        prevGap = gap; prevUV = at;
    }
    return prevUV;
}

#endif
