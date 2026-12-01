// Task 4.08 PR C-c (the owner's A3-1; 2026-12-01: "dramatic to form cornices in some areas ... noticeable in game"): the
// wind lips and cornices on the site's lee crests (Domain/Snow/LeeCrests: where the ground breaks over into a steep lee
// drop downwind of the site's storm and clearing winds, open upwind, no forest). Included by SnowEdge.hlsl (the shell) and
// Cornice.shader; its C# twin is Presentation/WindLips.cs.
// - The lip map (_LipMap, 2 m, the crests' box only): R the signed distance to the nearest crest (± LipReach, + toward the
//   lee), G its score (0-1, 0 none), B its cornice share (the site's best crests, LeeCrests.CorniceRankStart). Trails, lift
//   lines, roads, buildings and earthwork zero G and B under them.
// - The lip: on the shell, a rounded roll along every scored crest, highest over the break: LipShare of the snow's depth
//   (at most LipMost), from LipLeast of snow, full at LipFull, as strong as the crest's score up to LipScoreFull. It slopes
//   back over LipBack × its height on the windward side and LipOut × on the lee. The vertices take its height; its slope
//   comes per pixel (WindLipSlope), as the wells' does.
// - The cornice: on the site's best crests (about the top 10-20 % of its crest length), a curl of snow hanging out over the drop,
//   CorniceShare × the depth out (at most CorniceMost) and CorniceThick × the depth thick (at most CorniceThickMost), drawn
//   by Cornice.shader. The crack line: a thin shade CrackBack × its reach behind the break, where it would break.
#ifndef MP_WIND_LIPS_INCLUDED
#define MP_WIND_LIPS_INCLUDED

TEXTURE2D(_LipMap); SAMPLER(sampler_LipMap);
float4 _LipRect;     // the map's west and south (world metres) and 1 / its width and depth (metres)
float4 _LipParams;   // x: on (1 once the map is in; 0 under -windlips off), y: 1 under -lipsdebug

static const float LipReach = 12;
static const float LipShare = 0.5;
static const float LipMost = 2.0;
static const float LipLeast = 0.4;
static const float LipFull = 0.8;
static const float LipScoreFull = 0.5;
static const float LipBack = 2.5;
static const float LipBackLeast = 2;
static const float LipOut = 0.8;
static const float LipOutLeast = 1;
static const float LipStep = 0.25;
static const float CorniceShare = 2.2;
static const float CorniceMost = 6;
static const float CorniceThick = 1.1;
static const float CorniceThickMost = 3;
static const float CorniceLeast = 0.6;
static const float CrackBack = 0.6;
static const float CrackWidth = 0.25;
static const float CrackShade = 0.45;
static const float LoadStep = 2;
static const float LoadNear = 8;
static const float LoadFar = 16;
static const float ScoopIn = 1;
static const float ScoopReach = 1.3;
static const float ScoopLeave = 0.15;

// (signed metres to the crest, + lee; its score; its cornice share). Off the map: no crest.
float3 WindLipAt(float2 xz)
{
    float2 uv = (xz - _LipRect.xy) * _LipRect.zw;
    UNITY_BRANCH
    if (_LipParams.x < 0.5 || any(uv < 0) || any(uv > 1)) return float3(LipReach, 0, 0);
    float3 t = SAMPLE_TEXTURE2D_LOD(_LipMap, sampler_LipMap, uv, 0).rgb;
    return float3((t.r * 2 - 1) * LipReach, t.g, t.b);
}

// The depth a crest's lip and cornice grow from (metres): the deepest of the snow here, on the crest and LoadNear and
// LoadFar down its lee, as the storms load the lee (the wind scours the break itself). The lee's way is the distance's
// slope (LoadStep forward differences). lip: WindLipAt(xz).
float WindLipLoaded(float2 xz, float3 lip, float depth)
{
    float2 g = float2(WindLipAt(xz + float2(LoadStep, 0)).x, WindLipAt(xz + float2(0, LoadStep)).x) - lip.x;
    float2 o = g / max(length(g), 1e-4);
    float2 c = xz - o * lip.x;
    float a = SnowLift8At(float3(c.x, 0, c.y));
    float b = SnowLift8At(float3(c.x + o.x * LoadNear, 0, c.y + o.y * LoadNear));
    float f = SnowLift8At(float3(c.x + o.x * LoadFar, 0, c.y + o.y * LoadFar));
    return max(depth, max(a, max(b, f)));
}

// The lip's full height (metres) over snow this deep.
float WindLipHeight(float depth) { return min(LipShare * depth, LipMost) * smoothstep(LipLeast, LipFull, depth); }

// The roll's shape across the crest (0-1): (1 - t²)² out to its width either side.
float WindLipShape(float d, float height)
{
    float w = d < 0 ? max(LipBackLeast, LipBack * height) : max(LipOutLeast, LipOut * height);
    float t = saturate(abs(d) / w);
    float q = 1 - t * t;
    return q * q;
}

float WindLipFrom(float2 lip, float depth)
{
    float h = WindLipHeight(depth) * saturate(lip.y / LipScoreFull);
    return h * WindLipShape(lip.x, h);
}

// A cornice's reach out over the drop and its thickness (metres), over snow this deep, on a crest with this cornice share.
float2 CorniceSize(float depth, float share)
{
    float c = share * smoothstep(CorniceLeast, CorniceLeast + 0.4, depth);
    return float2(min(CorniceShare * depth, CorniceMost), min(CorniceThick * depth, CorniceThickMost)) * c;
}

// The scoop under a cornice (metres taken off the snow, 0 or more): the wind hollows the lee below the curl, so it hangs
// clear of the loaded slope. From the break it deepens over ScoopIn to all but ScoopLeave of the snow, and ends ScoopReach ×
// the cornice's reach out. d: metres from the crest (+ lee); share: the crest's cornice share.
float WindLipScoop(float d, float share, float load, float depth)
{
    UNITY_BRANCH
    if (share <= 0 || d <= 0) return 0;
    float w = CorniceSize(load, share).x * ScoopReach;
    UNITY_BRANCH
    if (w <= 0.05) return 0;
    return max(0, depth - ScoopLeave) * share * smoothstep(0, ScoopIn, d) * (1 - smoothstep(0.7 * w, w, d));
}

// The lip less the scoop at a point (lip: WindLipAt there) over snow this deep, its crest loaded to load.
float WindLipAdded(float3 lip, float load, float depth) { return WindLipFrom(lip.xy, load) - WindLipScoop(lip.x, lip.z, load, depth); }

// What the lip adds to the shell's lift at a point over snow this deep (less under a cornice: the scoop).
float WindLipLift(float2 xz, float depth)
{
    float3 lip = WindLipAt(xz);
    UNITY_BRANCH
    if (lip.y <= 0) return 0;
    return WindLipAdded(lip, WindLipLoaded(xz, lip, depth), depth);
}

// The lip's slope (dh/dx, dh/dz) at a pixel: central differences LipStep either side.
float2 WindLipSlope(float2 xz, float depth)
{
    float3 lip = WindLipAt(xz);
    UNITY_BRANCH
    if (lip.y <= 0) return 0;
    float load = WindLipLoaded(xz, lip, depth);
    UNITY_BRANCH
    if (load <= LipLeast) return 0;
    float ex = WindLipAdded(WindLipAt(xz + float2(LipStep, 0)), load, depth), wx = WindLipAdded(WindLipAt(xz - float2(LipStep, 0)), load, depth);
    float nz = WindLipAdded(WindLipAt(xz + float2(0, LipStep)), load, depth), sz = WindLipAdded(WindLipAt(xz - float2(0, LipStep)), load, depth);
    return float2(ex - wx, nz - sz) / (2 * LipStep);
}

// The crack line behind a cornice: a multiplier for the snow's light (1 off it). px: metres a pixel there.
float WindLipCrack(float2 xz, float depth, float px)
{
    float3 lip = WindLipAt(xz);
    UNITY_BRANCH
    if (lip.z <= 0 || lip.x > 0) return 1;
    float reach = CorniceSize(WindLipLoaded(xz, lip, depth), lip.z).x;
    UNITY_BRANCH
    if (reach <= 0.05) return 1;
    float width = max(CrackWidth, px);
    float on = 1 - smoothstep(0, width, abs(lip.x + CrackBack * reach));
    return 1 - CrackShade * on * (CrackWidth / width) * lip.z;
}

#endif
