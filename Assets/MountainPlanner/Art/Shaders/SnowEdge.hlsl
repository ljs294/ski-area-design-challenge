// Task 4.08 PR C-a (plan C1; the owner's A3-1, "a separate snow layer on top of the ground"): the snow has an edge and a
// body. Included after Snow.hlsl by MountainTerrain.shader; its C# twin is Presentation/SnowEdge.cs (the cursor, skiers and
// camera stand on the same height).
// - Smoothing (C2): deep snow fills the earth's hollows and rounds its bumps. The shell's top is the earth averaged over
//   about 7 m plus the depth, wherever the snow is deep enough; a bump taller than the snow pokes through it bare. The
//   average is 16 bilinear reads of the tile's own heightmap in the vertex stage (no new map). Within 2.5 m of a tile's
//   side the reads draw in to the vertex, so two tiles agree on their shared edge (no seam). Not on the trails: their fine
//   snow already sets their surface.
// - The edge (C1): the 8 m curve tapers the snow over 16 m, so its edge read as a soft white blob on white ground. Here
//   the edge sits low on the taper, along a wandering line (noise, a metre or two across), and the snow inside rises to the
//   depth the taper is heading for over a short rounded bank about as wide as the snow is deep. The ground's white ends on
//   the same line (one edge), with a thin shade at the bank's foot and, while the snow is melting, a metre of wet ground.
#ifndef MP_SNOW_EDGE_INCLUDED
#define MP_SNOW_EDGE_INCLUDED
#include "TreeWells.hlsl"   // task 4.08 PR C-b: the wells round trees lower the snow as drawn
#include "WindLips.hlsl"    // task 4.08 PR C-c: the wind lips on the lee crests raise it

float4 _SnowEdgeParams;   // x: on (1), 0 under -snowedges off (the review's A/B)

// The edge. P, the depth the taper is heading for, is the 8 m curve EdgeAheadMetres up the lift's slope (never less than
// the lift; the curve's step from bare to deep spans about 32 m); the edge sits where the lift is EdgeAt of it, ± EdgeWander
// along the noise.
static const float EdgeAheadMetres = 12;
static const float EdgeAt = 0.12;
static const float EdgeWander = 0.10;
// The bank: about as wide as the snow is deep (× EdgeBankPerDepth), between EdgeBankLeast and EdgeBankMost metres.
static const float EdgeBankPerDepth = 1.2;
static const float EdgeBankLeast = 0.4;
static const float EdgeBankMost = 1.6;
// Thin snow at the edge still stands its own thickness within this many metres of the line (a small step, not a feather).
static const float EdgeLipMetres = 0.3;
// Where the lift is this share of P and more the snow is taken as even, and the edge lets go of it by P.
static const float EdgeEvenFrom = 0.9;
// Deep and thin snow (owner 2026-11-29, after gate 5: spring's melt-outs are snow under 5 cm, painted on the ground, and
// showed no edge). Where the depth ahead is EdgeDepthFull and more the deep edge above holds; under EdgeDepthLeast the thin
// one: the layer ends where the lift falls under EdgeThinAt (plus or minus the wander, so thin snow lies in ragged patches)
// and stands EdgeThinLayer tall inside, so the shell draws it as a layer with its lip; between, a blend.
static const float EdgeDepthLeast = 0.05;
static const float EdgeDepthFull = 0.20;
static const float EdgeThinAt = 0.02;
static const float EdgeThinWander = 1.6;
static const float EdgeThinLayer = 0.07;
// The ground's speckled dusting stays away from an edge: bare within EdgeBareNear metres of one, back by EdgeBareFar.
static const float EdgeBareNear = 2;
static const float EdgeBareFar = 4;
// The noise's octaves (metres a cell): two in the geometry, a third on the pixel.
static const float EdgeNoiseCoarse = 3.0;
static const float EdgeNoiseMid = 1.2;
static const float EdgeNoiseFine = 0.45;
// The ground beyond the edge: the foot's shade (metres out, darkening) and, while melting, the wet ground.
static const float EdgeFootMetres = 0.35;
static const float EdgeFootShade = 0.35;
static const float EdgeWetMetres = 1.5;
static const float EdgeWetDarken = 0.45;

// Smoothing: none under FillLeast of snow, in full from FillFull; a hollow fills by at most the depth and FillMost metres.
static const float FillLeast = 0.10;
static const float FillFull = 0.60;
static const float FillMost = 1.5;
// The box's reads, in heightmap samples from the vertex along each axis (± these, 4 × 4; each bilinear read is two samples'
// mean, so the box spans 7 samples with the middle one counted twice).
static const float FillTapNear = 0.5;
static const float FillTapFar = 2.5;

// An integer hash of a lattice cell (exact, so neighbouring cells agree on their shared corners; the twin's is the same).
float SnowEdgeHash(int2 c)
{
    uint h = (asuint(c.x) * 0x8DA6B343u) ^ (asuint(c.y) * 0xD8163841u) ^ 0x5BD1E995u;
    h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
    h = (h ^ (h >> 12)) * 0x297A2D39u;
    return (h >> 8) / 16777215.0;
}

float SnowEdgeValue(float2 p)
{
    int2 i = (int2)floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(SnowEdgeHash(i), SnowEdgeHash(i + int2(1, 0)), f.x),
                lerp(SnowEdgeHash(i + int2(0, 1)), SnowEdgeHash(i + int2(1, 1)), f.x), f.y);
}

// The edge's wander at a point, −0.5 to 0.5: two octaves (the geometry's), and a third on the pixel.
float SnowEdgeNoise(float2 xz, bool fine)
{
    float n = SnowEdgeValue(xz / EdgeNoiseCoarse) * 0.6 + SnowEdgeValue(xz / EdgeNoiseMid + 17.3) * 0.4;
    if (fine) n = n * 0.8 + SnowEdgeValue(xz / EdgeNoiseFine + 41.7) * 0.2;
    return n - 0.5;
}

// The lift (metres) and how far the fine trail snow holds the point (g), with the lift's slope when asked: Snow.hlsl's
// SnowLiftAt and SnowLiftSlope in one, reading the fine curve once.
void SnowLiftFull(float3 positionWS, bool slopes, out float lift, out float trail, out float2 slope)
{
    lift = 0; trail = 0; slope = 0;
    UNITY_BRANCH
    if (_SnowLiftParams.x <= 0) return;
    float l8 = SnowLift8At(positionWS);
    float r; float2 dr, dg;
    FineLift(positionWS, r, trail, dr, dg, slopes);
    lift = max(0, l8 * (1 - trail) + r * _SnowLiftParams.x);
    if (slopes) slope = SnowLift8Slope(positionWS) * (1 - trail) - dg * l8 + dr * _SnowLiftParams.x;
}

// The depth the taper heads for at a point (P): the 8 m curve EdgeAheadMetres up the lift's slope, at least the lift.
float SnowEdgeAhead(float3 positionWS, float lift, float2 slope)
{
    float len = length(slope);
    UNITY_BRANCH
    if (len < 1e-4) return lift;
    return max(lift, SnowLift8At(positionWS + float3(slope.x, 0, slope.y) * (EdgeAheadMetres / len)));
}

// The lift as drawn by the edge, from the lift L, its slope's length, the depth ahead P and the noise there: 0 outside the
// edge; a short lip and a rounded bank up to P inside it; L itself where the snow lies even (and on the trails, whose own
// fine snow sets their sides). into: metres inside the edge (negative outside). rise: the drawn lift's rise a metre
// inward over the bank (0 elsewhere), for the normal. fade: how far the edge holds the point (0 on even snow).
float SnowEdgeShown(float lift, float slopeLength, float P, float noise, float trail, out float into, out float rise, out float fade)
{
    P = max(P, lift);
    float u = lift / max(P, 1e-4);
    // Deep: the edge low on the taper, a bank up to P.
    float intoDeep = clamp((u - (EdgeAt + 2 * EdgeWander * noise)) * P / max(slopeLength, 1e-3), -50, 50);
    float W = clamp(P * EdgeBankPerDepth, EdgeBankLeast, EdgeBankMost);
    float t = saturate(intoDeep / W);
    float bank = P * t * t * (3 - 2 * t);
    float lip = lift * saturate(intoDeep / EdgeLipMetres);
    float fadeDeep = 1 - smoothstep(EdgeEvenFrom, 1.0, u);
    float edgeDeep = lerp(lift, intoDeep > 0 ? max(lip, bank) : 0, fadeDeep);
    float riseDeep = intoDeep > 0 ? (bank > lip ? P * 6 * t * (1 - t) / W : (intoDeep < EdgeLipMetres ? lift / EdgeLipMetres : 0)) : 0;
    // Thin: a layer EdgeThinLayer tall where the lift is over EdgeThinAt (with the wander).
    float intoThin = clamp((lift - EdgeThinAt * (1 + EdgeThinWander * noise)) / max(slopeLength, 2e-3), -50, 50);
    float edgeThin = intoThin > 0 ? max(lift, EdgeThinLayer * saturate(intoThin / EdgeLipMetres)) : 0;
    float riseThin = intoThin > 0 && intoThin < EdgeLipMetres ? EdgeThinLayer / EdgeLipMetres : 0;
    // Gate 6: thin snow is a layer on the trails too (left out, a trail's 2 m blocks kept the painted dusting beside the
    // layer and drew straight lines and steps along its sides); deep trail snow keeps the fine field's own sides.
    float strong = smoothstep(EdgeDepthLeast, EdgeDepthFull, P);
    into = lerp(intoThin, lerp(intoDeep, 50, trail), strong);
    fade = lerp(1, (1 - trail) * fadeDeep, strong);
    rise = lerp(riseThin, (1 - trail) * riseDeep * fadeDeep, strong);
    return lerp(edgeThin, lerp(edgeDeep, lift, trail), strong);
}

// The earth round a vertex through its tile's heightmap: its height, the box's mean and the box's slope (a least-squares
// plane over the 16 reads; dh/dx, dh/dz per metre). s: how far the reads reach along each axis (0 on the tile's side).
void EarthBox(float2 uv, out float h, out float mean, out float2 slope, out float2 s)
{
    float res = max(_HeightmapParams.x, 2);
    float2 c = uv * (res - 1);
    s = saturate(min(c, res - 1 - c) / FillTapFar);
    float4 o = float4(-FillTapFar, -FillTapNear, FillTapNear, FillTapFar);
    float unit = _HeightmapParams.y;
    h = SAMPLE_TEXTURE2D_LOD(_Heightmap, sampler_mp_linear_clamp, (c + 0.5) / res, 0).r * unit;
    float sum = 0;
    float2 m = 0;
    [unroll] for (int j = 0; j < 4; j++)
    {
        [unroll] for (int k = 0; k < 4; k++)
        {
            float v = SAMPLE_TEXTURE2D_LOD(_Heightmap, sampler_mp_linear_clamp, (c + float2(o[k] * s.x, o[j] * s.y) + 0.5) / res, 0).r * unit;
            sum += v;
            m += float2(o[k], o[j]) * v;
        }
    }
    mean = sum / 16;
    // Σ o² over a row is 13, four rows: the plane's slope per sample is m / 52 (÷ s where the reads drew in).
    slope = m / (52 * max(s, 0.05) * max(_HeightmapParams.z, 1e-3));
}

// The snow's body at a vertex (the shell's and the ground's vertex stages). earthSlope: the earth's slope there (dh/dx, dh/dz)
// as the vertex's normal has it. lift and slope: the shell's drawn lift and its slope (the ground needs neither); fill: what
// the smoothing adds to the lift (negative over a bump); smooth: how far the smoothing holds (0-1).
struct SnowBody { float lift; float2 slope; float fill; float smooth; float2 grad; };   // grad: the undrawn lift's slope

SnowBody SnowBodyEdgeAt(float3 positionWS, float2 uv, float2 earthSlope, bool shell)
{
    SnowBody b;
    float lift, trail;
    float2 slope;
    SnowLiftFull(positionWS, true, lift, trail, slope);
    b.lift = lift; b.slope = slope; b.fill = 0; b.smooth = 0; b.grad = slope;
    UNITY_BRANCH
    if (_SnowEdgeParams.x < 0.5 || lift <= 0) return b;
    float w = smoothstep(FillLeast, FillFull, lift) * (1 - trail);
    UNITY_BRANCH
    if (w > 0)
    {
        float h, mean;
        float2 boxSlope, reach;
        EarthBox(uv, h, mean, boxSlope, reach);
        b.fill = clamp(mean - h, -lift, min(lift, FillMost)) * w;
        b.smooth = w;
        // The surface's slope is the box's (where the reads reach), not the lidar's.
        float2 smoothSlope = lerp(earthSlope, boxSlope, smoothstep(0, 1, reach));
        b.slope += (smoothSlope - earthSlope) * w;
    }
    if (shell)
    {
        float into, rise, fade;
        float len = length(slope);
        float shown = SnowEdgeShown(lift, len, SnowEdgeAhead(positionWS, lift, slope), SnowEdgeNoise(positionWS.xz, false), trail, into, rise, fade);
        float2 dir = len > 1e-5 ? slope / len : 0;
        // The drawn lift's slope: the lift's own where the snow lies even, the bank's up its face (rise carries the fade),
        // and the smoothing's on top.
        b.slope = (b.slope - slope) + slope * (1 - fade) + dir * rise;
        b.lift = shown > 0 ? max(0, shown + b.fill) : 0;
    }
    return b;
}

// Task 4.08 PR C-b: the shell's lift drops into the wells round trees (the walls' slope is the pixel's, TreeWellSlope).
// PR C-c: and rises in the lips over the lee crests (their slope is the pixel's too, WindLipSlope).
SnowBody SnowBodyAt(float3 positionWS, float2 uv, float2 earthSlope, bool shell)
{
    SnowBody b = SnowBodyEdgeAt(positionWS, uv, earthSlope, shell);
    UNITY_BRANCH
    if (shell)
    {
        b.lift = TreeWellLowered(positionWS.xz, b.lift);
        b.lift += WindLipLift(positionWS.xz, b.lift);
    }
    return b;
}

// The lift as drawn at a pixel (the shell's clip and shine, the ground's cover), the same for the shell and the ground: the
// edge from the pixel's own lift and the lift's slope the vertex stage found (grad, interpolated; gate 4: the slope from
// screen derivatives was noisy enough to speckle the clip), plus the vertex stage's fill. lift: the pixel's undrawn lift.
float SnowShownPixel(float3 positionWS, float fill, float2 grad, out float into, out float lift, out float trail)
{
    float2 unused;
    SnowLiftFull(positionWS, false, lift, trail, unused);
    into = 50;
    UNITY_BRANCH
    if (_SnowEdgeParams.x < 0.5) { float bare = TreeWellLowered(positionWS.xz, lift); return bare + WindLipLift(positionWS.xz, bare); }
    float rise, fade;
    float shown = SnowEdgeShown(lift, length(grad), SnowEdgeAhead(positionWS, lift, grad), SnowEdgeNoise(positionWS.xz, true), trail, into, rise, fade);
    float drawn = TreeWellLowered(positionWS.xz, shown > 0 ? max(0, shown + fill) : 0);
    return drawn + WindLipLift(positionWS.xz, drawn);
}

float SnowShownPixel(float3 positionWS, float fill, float2 grad, out float into, out float lift)
{
    float trail;
    return SnowShownPixel(positionWS, fill, grad, into, lift, trail);
}

// The ground just past the edge: its foot's shade and, while the snow there is melting (corn, loose or wet granular, wet
// powder), wet dark ground. 1 elsewhere; a multiplier for the bare ground's albedo.
float SnowEdgeGround(float3 positionWS, float into)
{
    UNITY_BRANCH
    if (_SnowEdgeParams.x < 0.5 || into >= 0 || into < -EdgeWetMetres) return 1;
    float foot = 1 - EdgeFootShade * saturate(1 + into / EdgeFootMetres);
    int2 cell = clamp(int2(floor(SnowUV(positionWS.xz) * _SnowDepthSize.xy)), int2(0, 0), int2(_SnowDepthSize.xy) - 1);
    int type = (int)round(LOAD_TEXTURE2D(_SnowSurfaceMap, cell).r * 255);
    bool melting = type == 6 || type == 8 || type == 9 || type == 10;
    float wet = melting ? EdgeWetDarken * saturate(1 + into / EdgeWetMetres) : 0;
    return foot * (1 - wet);
}

#endif
