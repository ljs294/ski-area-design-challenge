#ifndef MOUNTAINPLANNER_TRACKS
#define MOUNTAINPLANNER_TRACKS

// Task 4.08 B2b (plan t1, owner 2026-11-28; t3 owner 2026-11-29: fewer but more varied lines, some much bigger S-turns
// across the trail): ski tracks on a trail's soft snow, from the simulation's passes.
// Three families of skier carve the snow: short turns, medium turns, and big round turns across the trail. Each family
// cuts the trail, across (the offset u from the centreline, metres), into slots of its own width, wide enough for its
// swing, so a pixel need only ask the three slots round it. Each slot may hold one line: whether it does comes from the
// passes (more passes, more lines; the big turners fewest), decided for the whole slot, so a line never switches on and off
// along a lane (R10). A line swings in S-turns down the trail by the ribbon's rows (B2a), so it follows the trail round
// bends and on traverses (R9), and no two turns are alike: each turn's length and size wander. A pair of narrow grooves for
// skis, one wide one for a board (one line in four). Close up a groove takes the sun on its walls (the normal); further
// off each groove widens to a pixel with its strength cut to match, so a line keeps its average shade until it is smaller
// than a slot and becomes the mean, the same numbers near and far (R11).

static const float TrackDepthMetres = 0.12;     // powder's groove (t4: much bolder, a trench in powder)
static const float TrackRowMetres = 6.0;        // a ribbon row's nominal length: turn lengths are kept in rows
static const float TrackSkiApart = 0.11;        // half the distance between a pair's grooves
static const float TrackSkiHalf = 0.07;         // a ski's groove, half its width (the powder it pushed aside)
static const float TrackBoardHalf = 0.18;       // a board's
static const float TrackShade = 0.85;           // how dark a groove's floor is on the sun

// The families: x the slot (m); y, z the swing's least and most (m); w the turn length's least (m, the most twice it less a
// little, below). TrackFamilyOn: x the passes over which a slot's chance of a line rises (1 - exp(-passes / x)), y its most.
// The slot fits the swing: the centre's jitter (0.3 slot) plus the swing is under a slot, so three slots answer a pixel.
static const float4 TrackFamily[3] = { float4(3.0, 0.6, 1.6, 5.0), float4(4.4, 1.2, 2.6, 9.0), float4(9.0, 3.0, 6.0, 18.0) };
static const float TrackFamilyLongest[3] = { 9.0, 16.0, 34.0 };
static const float2 TrackFamilyOn[3] = { float2(25, 1.0), float2(30, 1.0), float2(12, 0.9) };

uint TrackHash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
    return x;
}

// A line's numbers: the bytes of its two hashes (t7: two hashes a line, not nine).
float TrackByte(uint h, uint i) { return (((h >> (8u * i)) & 255u) + 0.5) / 256.0; }

// One groove of half width hw at a distance d: its depth share (0-1) and its slope across (per metre).
void TrackGroove(float d, float hw, float strength, inout float depth, inout float slope)
{
    float t = d / hw;
    if (abs(t) < 1)
    {
        float q = 1 - t * t;
        depth += strength * q * q;
        slope += strength * 4 * t * q / hw;
    }
}

struct TrackLook { float slope; float shade; float cover; };

// A turn's size is at most this much its swing (0.85 + 0.25).
static const float TrackSizeMost = 1.1;

// The width a line's shade covers, on average (three in four skiers' pairs, one in four boards): a groove's floor shades
// 8/15 of its width (q squared across it), a fifth more for the lean of the turns. The near lines average to it (R11).
static const float TrackMeanWidth = (0.75 * 4 * TrackSkiHalf + 0.25 * 2 * TrackBoardHalf) * 0.64;

// A slot's chance of a line in family f at these passes.
float TrackFamilyChance(int f, float passes) { return TrackFamilyOn[f].y * (1 - exp(-passes / TrackFamilyOn[f].x)); }

// u: the offset across (m); rows: the ribbon's rows down the trail; rateRows: rows a metre; passes: the passes here (the
// mean); linePasses: the passes that decide the lines (smoothed along and across, so a border between two segments' passes
// is a ragged band of line ends, not a straight edge); px: metres a pixel; seed: the trail's; lines: whether the ribbon is
// one here (else the mean only).
TrackLook TrackLinesAt(float u, float rows, float rateRows, float passes, float linePasses, float px, uint seed, bool lines)
{
    TrackLook o = (TrackLook)0;
    float cover = 0;
    [unroll] for (int f = 0; f < 3; f++) cover += TrackFamilyChance(f, passes) / TrackFamily[f].x;
    o.cover = saturate(cover * TrackMeanWidth);
    float meanShade = o.cover * TrackShade;
    // Past about a short turn's slot a pixel, the mean alone.
    float lineW = lines ? 1 - smoothstep(0.5, 1.0, px / 1.4) : 0;
    o.shade = meanShade * (1 - lineW);
    [branch] if (lineW > 0.001)
    {
        float depthSum = 0, slopeSum = 0;
        float near = 1 - smoothstep(0.6, 1.2, px / TrackSkiHalf);   // the walls by the normal while a groove spans a few pixels
        [unroll] for (int f = 0; f < 3; f++)
        {
            float4 fam = TrackFamily[f];
            float on = TrackFamilyChance(f, linePasses);
            int k0 = (int)floor(u / fam.x);
            [unroll] for (int j = -1; j <= 1; j++)
            {
                int k = k0 + j;
                uint h = TrackHash(seed * 8u + (uint)f + (uint)(k + 65536) * 0x27d4eb2du);
                // A slot's line is there or not (a narrow fade, so the smoothed passes stagger the line ends).
                float lineOn = saturate((on - TrackByte(h, 0u)) / 0.08 + 0.5);
                float swing = lerp(fam.y, fam.z, TrackByte(h, 1u));
                float centre = (k + 0.5 + (TrackByte(h, 2u) - 0.5) * 0.6) * fam.x;
                // t7: a line whose largest turn can't reach the pixel is dropped before its turns are worked out (a groove's
                // width across grows with the line's lean, at most about 2.5x on the tightest turns, so 3x it).
                [branch] if (lineOn > 0 && abs(u - centre) < TrackSizeMost * swing + 3 * (TrackBoardHalf + 0.75 * px))
                {
                    uint h2 = TrackHash(h ^ 0x9e3779b9u);
                    bool board = TrackByte(h, 3u) < 0.25;
                    float turnMetres = lerp(fam.w, TrackFamilyLongest[f], TrackByte(h2, 0u));
                    float c = TrackRowMetres / turnMetres;   // turns a row
                    float r5 = TrackByte(h2, 1u), r6 = TrackByte(h2, 2u), r7 = TrackByte(h2, 3u);
                    // Each turn its own: the phase runs unevenly (some turns longer, some shorter), the size wanders.
                    float a1 = rows * c * 0.31 + r6 * 9.0;
                    float phase = (rows * c + r5 + 0.22 * sin(a1) + 0.10 * sin(rows * c * 0.77 + r7 * 5.0)) * 6.2831853;
                    float dPhase = c * rateRows * 6.2831853;   // a metre down (the turns' unevenness left out of the lean)
                    float size = swing * (0.85 + 0.25 * sin(rows * c * 0.43 + r5 * 17.0));
                    float sn, cs;
                    sincos(phase, sn, cs);
                    float x = centre + size * sn;
                    float lean = size * cs * dPhase;   // the line's drift across a metre down
                    float stretch = rsqrt(1 + lean * lean);
                    float d = (u - x) * stretch;
                    float depth = 0, slope = 0;
                    [branch] if (board || px > TrackSkiApart)
                    {
                        float hw = board ? TrackBoardHalf : TrackSkiApart + TrackSkiHalf;
                        float width = board ? 2 * TrackBoardHalf : 4 * TrackSkiHalf;
                        float hwE = max(hw, 0.75 * px);
                        TrackGroove(d, hwE, min(width / (2 * hwE), 1), depth, slope);
                    }
                    else
                    {
                        float hwE = max(TrackSkiHalf, 0.75 * px);
                        float s = TrackSkiHalf / hwE;
                        TrackGroove(d - TrackSkiApart, hwE, s, depth, slope);
                        TrackGroove(d + TrackSkiApart, hwE, s, depth, slope);
                    }
                    depthSum += depth * lineOn;
                    slopeSum += slope * stretch * lineOn;
                }
            }
        }
        o.slope = slopeSum * TrackDepthMetres * near * lineW;
        // Close up the walls take the sun by the normal and the floor still lies in its own shade (t4).
        o.shade += saturate(depthSum) * TrackShade * (1 - 0.6 * near) * lineW;
    }
    return o;
}

#endif
