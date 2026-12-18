// Task 4.50 slice 3 part 2 (owner 2026-11-25): the building lamps' light on whatever is near them at night, the walls,
// decks, lift steel, ground and snow alike (LampLightMap). LampLight(position, normal) is the light falling on a surface
// there, in the scene's light units: the caller multiplies its diffuse colour by it and adds that in, as it does the moon.
// A pixel reads its 32 m tile in the table (_LampCells): almost everywhere no lamp reaches, one read and out. Otherwise
// at most 16 lamps, each a real fixture's light (round 2, owner 2026-11-26: the first, a hard cone, read as a stage
// spotlight painted on the doors):
// - its spread: brightest along its aim and falling away smoothly (cos^n, a tenth at its cone's edge), with no edge;
// - shielded: nothing above the lens's own height, so no glow up a wall or over a door hood;
// - the inverse square from a metre out (no hot spot beside the lens), fading to nothing at its range;
// - the wall-side clip: the light stays on the lamp's side of its wall, and the wall itself takes only a dim wash
//   (LampWallShare), so the pool on the ground carries the light, as it does under a real lamp;
// - the surface's facing. No shadows.
// The whole function is skipped by day (_LampParams.x = 0).
#ifndef MOUNTAINPLANNER_LAMP_LIGHT
#define MOUNTAINPLANNER_LAMP_LIGHT

// four float4 a lamp: lens xyz, range; colour × candela, level class (1 dusk, 2 in use); aim, its spread's power n
// (−1 all round); the wall's outward facing (zero when free-standing), how far behind the lens the wall is
StructuredBuffer<float4> _Lamps;
StructuredBuffer<int2> _LampCells;   // per tile: first index, count
StructuredBuffer<int> _LampIndex;
float4 _LampGrid;                    // the table's first tile column (x) and row (z), its width and depth in tiles
float4 _LampParams;                  // x on, y gain, z the dusk lamps' level, w the in-use lamps' level

#define LAMP_TILE_METRES 32.0
#define LampWallShare 0.35           // the wall a lamp is on takes this much of its light

// Task 4.33 Gate 4 (owner 2026-12-10): the groomers' lamps. They move, so they are a short list of their own
// (GroomerLights, one fixed array a frame) and not in the tile table: a pixel drops each machine by its distance, and
// only one near it works out that machine's three lights:
// - the front floodlights, one long even pool ahead: a beam that falls away smoothly to the sides and above and
//   below its aim (so the snow under the blade is not burnt out and the pool reaches far), the inverse square, the
//   surface's facing, fading to nothing at CAT_LAMP_REACH;
// - the rear work lamps, a short wide pool over the tiller;
// - the beacons, amber all round, flashing on the machine's own beat (BeaconFlash, the lens's own flash).
// What falls on a surface is eased under a ceiling (CatLampCeiling), so the machine's own blade and hood, a metre or
// two from the lenses, do not burn out. No shadows. None of this is compiled in when no machine is lit (keyword GROOMER_LAMPS, GroomerLights).
// A pixel finds its machines in a grid laid over them each frame (_CatCells, GroomerLights): one 32-bit mask a cell
// of the machines whose light can reach it, so almost everywhere it reads one number and is done, and beside a
// machine it works out that one (the first pass looped over every lit machine: up to 4.6 ms a frame with 32).
#if defined(GROOMER_LAMPS)   // on only while a machine is lit (GroomerLights): unlit scenes compile none of this
#define CAT_LAMP_MAX 32
#define CAT_LAMP_REACH 56.0
#define CatLampCeiling 0.55
float4 _CatLamps[CAT_LAMP_MAX * 4];  // a machine: front lens, its beat; front aim, its level; rear lens; rear aim
float4 _CatLampParams;               // x machines in the list; the front, rear and beacon strengths (candela × gain × night)
StructuredBuffer<uint> _CatCells;    // per cell: a bit for each machine (its place in the list) whose light reaches it
float4 _CatGrid;                     // the grid's first cell's corner (x, z), cells per metre, its width in cells
float4 _CatGridSize;                 // x its depth in cells

#endif

// A beacon's flash: two quick flashes a second (owner's question 6), on a beat of 0–1 a machine.
float BeaconFlash(float beat)
{
    float t = frac(_Time.y + beat);
    return step(t, 0.07) + step(0.15, t) * step(t, 0.22);
}

#if defined(GROOMER_LAMPS)
// A flood's light at a point `fromLens` metres from its lens: `spread` is 1/tan² of the half angles (across, up and
// down) at which the beam is down to 1/e.
float CatFlood(float3 fromLens, float3 aim, float3 normalWS, float range, float2 spread)
{
    float d2 = dot(fromLens, fromLens), r2 = range * range;
    float3 dir = fromLens * rsqrt(max(d2, 1e-6));
    float along = dot(dir, aim);
    float3 right = normalize(cross(float3(0, 1, 0), aim));
    float2 off = float2(dot(dir, right), dot(dir, cross(aim, right))) / max(along, 1e-3);
    float beam = along > 0.0 ? exp(-dot(off * off, spread)) : 0.0;
    float window = saturate(1.0 - d2 * d2 / (r2 * r2));
    return beam * window * window * saturate(dot(normalWS, -dir)) / (d2 + 1.0);
}

float3 CatLampLight(float3 positionWS, float3 normalWS)
{
    float3 sum = 0;
    int2 cell = int2(floor((positionWS.xz - _CatGrid.xy) * _CatGrid.z));
    int2 size = int2(_CatGrid.w, _CatGridSize.x);
    uint mask = 0;
    UNITY_BRANCH
    if (all(cell >= 0) && all(cell < size)) mask = _CatCells[cell.y * size.x + cell.x];
    UNITY_LOOP
    while (mask != 0)
    {
        int k = (int)firstbitlow(mask);
        mask &= mask - 1;
        float4 front = _CatLamps[k * 4];
        float3 fromFront = positionWS - front.xyz;
        UNITY_BRANCH
        if (dot(fromFront, fromFront) >= (CAT_LAMP_REACH + 4.0) * (CAT_LAMP_REACH + 4.0)) continue;
        float4 aim = _CatLamps[k * 4 + 1], rear = _CatLamps[k * 4 + 2], back = _CatLamps[k * 4 + 3];
        float3 fromRear = positionWS - rear.xyz;
        float3 white = float3(0.90, 0.95, 1.0);
        float3 e = white * (_CatLampParams.y * CatFlood(fromFront, aim.xyz, normalWS, CAT_LAMP_REACH, float2(5.0, 22.0))
                          + _CatLampParams.z * CatFlood(fromRear, back.xyz, normalWS, 24.0, float2(2.0, 7.5)));
        // the beacons, on the cab roof between the two
        float3 fromBeacon = positionWS - (lerp(front.xyz, rear.xyz, 0.3) + float3(0, 0.4, 0));
        float b2 = dot(fromBeacon, fromBeacon);
        float fade = saturate(1.0 - b2 * b2 / (14.0 * 14.0 * 14.0 * 14.0));
        float beacon = fade * fade * saturate(dot(normalWS, -fromBeacon * rsqrt(max(b2, 1e-6)))) / (b2 + 1.0);
        e += float3(1.0, 0.52, 0.10) * (_CatLampParams.w * BeaconFlash(front.w) * beacon);
        e *= aim.w;
        sum += e / (1.0 + e * (1.0 / CatLampCeiling));
    }
    return sum;
}
#endif

float3 LampLight(float3 positionWS, float3 normalWS)
{
    float3 sum = 0;
    int2 cell = int2(floor(positionWS.xz / LAMP_TILE_METRES)) - int2(_LampGrid.xy);
    int2 size = int2(_LampGrid.zw);
    // one return (FXC warns of an uninitialised result past early ones): off by day, or outside the table, count 0
    bool inside = _LampParams.x > 0.5 && all(cell >= 0) && all(cell < size);
    int2 list = int2(0, 0);
    UNITY_BRANCH
    if (inside) list = _LampCells[cell.y * size.x + cell.x];
    int count = min(list.y, 16);
    UNITY_LOOP
    for (int k = 0; k < count; k++)
    {
        int at = _LampIndex[list.x + k] * 4;
        float4 p = _Lamps[at];
        float3 toLamp = p.xyz - positionWS;
        float d2 = dot(toLamp, toLamp);
        float r2 = p.w * p.w;
        UNITY_BRANCH
        if (d2 >= r2) continue;
        float4 c = _Lamps[at + 1], a = _Lamps[at + 2], f = _Lamps[at + 3];
        float3 l = toLamp * rsqrt(max(d2, 1e-6));
        float window = saturate(1.0 - d2 * d2 / (r2 * r2));
        window *= window;
        float spread = a.w < 0.0 ? 1.0 : pow(saturate(dot(-l, a.xyz)), a.w);
        float shield = saturate((p.y - positionWS.y) / 0.15);
        float side = 1.0;
        if (dot(f.xyz, f.xyz) > 0.5)
        {
            float beyond = dot(positionWS - p.xyz, f.xyz) + f.w;   // metres out from the wall's plane
            side = saturate((beyond + 0.08) / 0.06);
            side *= lerp(1.0, LampWallShare, saturate(dot(normalWS, f.xyz)) * (1.0 - saturate(beyond / 0.5)));
        }
        float ndl = saturate(dot(normalWS, l));
        float level = c.w < 1.5 ? _LampParams.z : _LampParams.w;
        sum += c.rgb * (level * window * spread * shield * side * ndl / (d2 + 1.0));
    }
    sum *= _LampParams.y;
#if defined(GROOMER_LAMPS)
    sum += CatLampLight(positionWS, normalWS);   // task 4.33 Gate 4: the groomers' lamps (the keyword is on only while one is lit)
#endif
    return sum;
}

#endif
