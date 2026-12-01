// Task 4.08 PR C-b (plan C3; the owner's A3-1, tree wells): the snow sinks into a bowl round each tree, deepest at its
// trunk and about as wide as its crown, where the branches kept the snow off. Included by SnowEdge.hlsl; its C# twin is
// Presentation/TreeWells.cs.
// - The well map: ForestRenderer splats every tree near the camera into a 0.5 m map over a 256 m window (ForestCull.compute
//   WellSplat: the largest well over a texel, a flat floor out to WellFloor of the crown, walls rising to 0 at its edge;
//   a broadleaf tree's half as strong; gate 3: the first narrow dip barely read), again when the window moves 32 m. Past the window the wells fade out over its outer eighth.
// - The shell's lift drops by the well × the well's depth there: TreeWellShare of the snow, at most TreeWellMost metres,
//   from TreeWellLeast of snow, in full from TreeWellFull (a dusting has no wells). Its slope follows the well's walls, and
//   the well's floor sees less sky (TreeWellShade).
#ifndef MP_TREE_WELLS_INCLUDED
#define MP_TREE_WELLS_INCLUDED

TEXTURE2D(_TreeWellMap); SAMPLER(sampler_TreeWellMap);
float4 _TreeWellRect;   // x, y: the window's west and south (m); z: 1 / its side (m); w: on (1), 0 off or no forest

static const float TreeWellShare = 0.6;
static const float TreeWellMost = 1.5;
static const float TreeWellLeast = 0.10;
static const float TreeWellFull = 0.30;
static const float TreeWellFade = 0.125;
static const float TreeWellShade = 0.5;
// The owner's tycoon read (2026-11-30, after gate 5: mid-March's 25-50 cm under the trees made 15-30 cm wells that barely
// showed): a full well is at least TreeWellLeastDepth deep (its floor keeping TreeWellKeep of snow), and its snow is tinted
// a cool shade, TreeWellTint at the trunk.
static const float TreeWellLeastDepth = 0.4;
// A well's floor keeps this much snow (m; gate 7: down to the earth, the shallow wells were black pits).
static const float TreeWellKeep = 0.10;
static const float3 TreeWellTint = float3(0.50, 0.58, 0.78);

// How strongly a well holds a point (0-1): the well map, faded out over the window's outer eighth; 0 off it.
float TreeWellAt(float2 xz)
{
    UNITY_BRANCH
    if (_TreeWellRect.w < 0.5) return 0;
    float2 uv = (xz - _TreeWellRect.xy) * _TreeWellRect.z;
    if (any(uv <= 0) || any(uv >= 1)) return 0;
    float2 e = min(uv, 1 - uv);
    return SAMPLE_TEXTURE2D_LOD(_TreeWellMap, sampler_TreeWellMap, uv, 0).r * saturate(min(e.x, e.y) / TreeWellFade);
}

// How deep a full well is in snow lifted this much (m).
float TreeWellDepth(float lift)
{
    return min(min(max(TreeWellShare * lift, TreeWellLeastDepth), TreeWellMost), max(lift - TreeWellKeep, 0)) * smoothstep(TreeWellLeast, TreeWellFull, lift);
}

// The slope the wells add to snow lifted this much (dh/dx, dh/dz): the well map's slope by central differences
// TreeWellStep either side, × the well's depth. Per pixel on the shell (gate 1: at a lift's height the shell's vertices
// stand metres apart, too coarse for a 1-4 m bowl; the vertices take only the drop).
static const float TreeWellStep = 0.25;
float2 TreeWellSlope(float2 xz, float lift)
{
    UNITY_BRANCH
    if (lift <= 0 || _TreeWellRect.w < 0.5) return 0;
    float k = TreeWellDepth(lift);
    UNITY_BRANCH
    if (k <= 0) return 0;
    float2 g = float2(TreeWellAt(xz + float2(TreeWellStep, 0)) - TreeWellAt(xz - float2(TreeWellStep, 0)),
                      TreeWellAt(xz + float2(0, TreeWellStep)) - TreeWellAt(xz - float2(0, TreeWellStep)));
    return -k * g / (2 * TreeWellStep);
}

// How much of the tint a point's snow takes, its snow lifted this much before the well (0-1).
float TreeWellTinted(float2 xz, float lift)
{
    UNITY_BRANCH
    if (lift <= 0 || _TreeWellRect.w < 0.5) return 0;
    return TreeWellAt(xz) * smoothstep(TreeWellLeast, TreeWellFull, lift);
}

// The lift lowered by the well at a point.
float TreeWellLowered(float2 xz, float lift)
{
    UNITY_BRANCH
    if (lift <= 0 || _TreeWellRect.w < 0.5) return lift;
    return max(0, lift - TreeWellDepth(lift) * TreeWellAt(xz));
}

#endif
