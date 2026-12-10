"""Skogkatt 800 groomer: the hull, cab, engine cover, deck and tracks, with the blade and the tiller (task 4.33, build 4).

The machine's lines are in skogkatt_800.json (mm; x forward, y the machine's right, z up; origin on the centreline
under the third road wheel's axle, on the snow), measured from the maker's drawing and approved by the owner as Gate 1
Rev D (2026-12-09 PT). The asset's frame is the same (U, V, W).

How the body is drawn:
  cab      horizontal rings: the cab's plan outline stretched at each height between the side view's front line and
           its rear pillar, a little narrower toward the roof (the plan's roof outline), under a crowned roof.
  cover    stations along x: a rounded arch between the side view's top and bottom lines, as wide as the plan's cover.
  paint    the red, the charcoal, the black frames and the glazing are the side view's own outlines: every face of the
           two shells is cut along them where it lies in the side view (a constrained triangulation per face), so the
           door glass, the frame, the windshield's edge and the slanted colour split fall where they were measured, on
           both sides. Glazing is opaque (no cab interior). The red is the livery (mask 1): red for now, a player's
           colour later (owner).
  tracks   six rubber belts round the measured loop and 56 aluminium grouser bars a track, each bar the measured
           section (foot and spike) across the whole 1,648 mm; five road wheels, an idler and a 14-tooth sprocket a
           side (the guardrail: seven a side), each a part spinning on its own axle.
  deck     the sloped deck with its hitch notch, the cage rail and its leaning posts, the two rear fenders (the plan's
           outline under the side view's top line).
Tycoon (T3, the owner's accepted list): a large white 800 on each side behind the door, reading the right way on both
sides; full snow caps on the roof, deck and fenders (snow capacity 1); lamps and beacons at their real size.
The blade and its push frame are skogkatt_blade.py, the tiller skogkatt_tiller.py (both built into this asset as
moving parts); the winch is its own asset, skogkatt_800_winch, on the "winch" socket. LOD2 keeps the blade and the tiller
as two parts each so they still lift; LOD3 is boxes.
"""
import math

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import TRACK, MeshBuilder, Style

import skogkatt_blade as blade
import skogkatt_kit as kit
import skogkatt_tiller as tiller
from skogkatt_kit import MM, U, V, W, P, area2, by, emit, glyph, inside, interp, near, paint, rdp, rdp_closed, region, run

KIND = "groomer"
LODS = 4
SPEC = "skogkatt_800.json"
TARGETS = (29000, 5500, 760, 80)   # the groomer less its winch (32,000 / 6,000 / 900 / 100 whole): body, tracks, blade, tiller
SHARES = {"body": (21500, 4100, 560, 60), "blade": (3800, 780, 90, 10), "tiller": (3700, 620, 110, 10)}

WINCH_RAISE = 160.0   # mm: the winch's ring stands this far above the drawn one, on a taller foot, so that its drum guards turn
                      # clear of the engine cover all the way round (Gate 3: at the drawn height they cut 140 mm into it; the winch's build checks it)
JOIN = 1010.0         # where the engine cover's flank meets the cab's side (the cab is at its full width from here on)
WHEEL_Y = 1513.0      # the wheels' line across the track (photographs: a third of the way in from the outer edge)
HULL_Y = 440.0        # the hull's half width, between the tracks' inner edges
BELT_W, BELT_T = 215.0, 22.0

# per LOD: the cab's ring heights, the tolerance its plan and the paint's outlines are thinned to, the cover's stations
# and the steps of its shoulder arc, and a wheel's sides
CAB_Z = {
    0: (1000, 1040, 1150, 1256, 1303, 1404, 1527, 1648, 1768, 1886, 2002, 2116, 2228, 2338, 2446, 2552, 2640, 2715),
    1: (1000, 1256, 1303, 1527, 1768, 2002, 2228, 2446, 2552, 2715),
    2: (1000, 1303, 1886, 2552, 2715),
}
COVER_X = {
    0: (-127, -123, -114, -101, -82, -58, -30, 46, 121, 266, 403, 528, 640, 705, 753, 869, 940, 1010),
    1: (-127, -114, -82, -30, 121, 403, 640, 753, 869, 1010),
    2: (-127, -58, 403, 1010),
}
TOL = {0: 5.0, 1: 22.0, 2: 70.0}
ARC = {0: 4, 1: 2, 2: 1}
WHEEL_SIDES = {0: 14, 1: 8}


def styles(lod):
    shell = dict(group=1, crease=40.0) if lod < 2 else {}
    return {
        "red": Style("livery_gloss", snow=0.6, livery=1.0, **shell),
        "charcoal": Style("groomer_charcoal", snow=0.6, **shell),
        "glass": Style("groomer_glass", snow=0.2, **shell),
        "trim": Style("sign_black", snow=0.4, **shell),
        "white": Style("white", snow=0.4, **shell),
        "matte": Style("rubber", snow=0.4, **shell),
        "deck": Style("groomer_charcoal", snow=1.0),
        "roof": Style("livery_gloss", snow=1.0, livery=1.0, **shell),
        "hull": Style("groomer_charcoal", snow=0.0),
        "rubber": Style("rubber", snow=0.0),
        "belt": Style("rubber", snow=0.0, group=2, crease=50.0) if lod < 2 else Style("rubber"),
        "alu": Style("aluminium", snow=0.0),
        "bar": Style("aluminium", snow=0.0, slot=TRACK),   # the grouser bars: the track material, which rolls them (running)
        "rim": Style("paint_dark", snow=0.0),
        "steel": Style("paint_dark", snow=0.0),
        "silver": Style("aluminium", snow=0.3),
        # lenses carry the shader's lens marks in place of a livery mask: 5 a lens that glows at night in its own colour
        # (the lamps white, the tail lamps red), 6 the same, flashing (the beacons). The buildings' mark 3 takes the
        # accent's tint by day, which would darken a lamp here.
        "lens": Style("white", snow=0.0, livery=5.0),
        "amber": Style("lens_amber", snow=0.0, livery=6.0),
        "black": Style("sign_black", snow=0.5),
        # the shells' relief (LEVEL): the roof's brow, the door's seam and handle pocket, the cover's dished vent, the
        # side scoop's recess and drum cap, the tail lamps
        "brow": Style("sign_black", snow=0.6, **shell),
        "seam": Style("sign_black", snow=0.0, **shell),
        "pocket": Style("sign_black", snow=0.0, **shell),
        "recess": Style("sign_black", snow=0.1, **shell),
        "cap": Style("rubber", snow=0.2, **shell),
        "port": Style("paint_dark", snow=0.2, **shell),
        "vent": Style("rubber", snow=0.1, **shell),
        "slot": Style("rubber", snow=0.0, **shell),
        "bezel": Style("sign_black", snow=0.0, **shell),
        "tail": Style("lens_red", snow=0.0, livery=5.0),
        "perf": Style("grating", snow=0.3),         # perforated sheet: the exhaust shields, the blade's guard
        # the blade and its push frame
        "blade": Style("groomer_charcoal", snow=0.3),
        "blade_face": Style("groomer_charcoal", snow=0.3, group=4, crease=50.0) if lod < 2 else Style("groomer_charcoal", snow=0.3),
        "mesh": Style("sign_black", snow=0.5),
        "blade_face2": Style("rubber", snow=0.3, group=4, crease=50.0) if lod < 2 else Style("rubber", snow=0.3),
        "edge": Style("aluminium", snow=0.0),
        "frame": Style("groomer_charcoal", snow=0.2),
        "ram": Style("paint_dark", snow=0.0),
        "chrome": Style("aluminium", snow=0.0),
        # the tiller
        "cover": Style("livery_gloss", snow=1.0, livery=1.0, group=3, crease=40.0) if lod < 2 else Style("livery_gloss", snow=1.0, livery=1.0),
        "under": Style("sign_black", snow=0.0),
        "mat": Style("rubber", snow=0.0),
        "head": Style("sign_black", snow=1.0),
        "flap": Style("rubber", snow=0.6),
        "shaft": Style("galvanised", snow=0.0),
        "tooth": Style("aluminium", snow=0.0),
        "clear": Style("paint_grey", snow=0.4),     # the flaps' clear lower sheets, frosted
        "hose": Style("rubber", snow=0.0),
    }


# ---------------------------------------------------------------------------------------------------------------
# the body's measured lines
class Body:
    def __init__(self, b):
        sil = [tuple(p) for p in b["silhouette"]]
        self.cover_top = by(run(sil, (-30, 1946), (753, 2254)), 0)
        self.rear_hi = by(run(sil, (-127, 1498), (-30, 1946)), 0)
        self.rear_lo = by(run(sil, (-58, 1118), (-127, 1432)), 0)
        self.bottom = by(run(sil, (2301, 999), (-58, 1118)), 0)
        self.roof = by(run(sil, (925, 2754), (2372, 2743)), 0)
        self.front = by(run(sil, (2372, 2743), (2612, 922)), 1)
        self.pillar = by(run(sil, (753, 2254), (917, 2607)), 1)
        cover = [tuple(p) for p in b["plan_cover"]]
        cover = cover[:max(range(len(cover)), key=lambda i: cover[i][0]) + 1]   # the outer line, to its front end
        # the plan draws the cover's rear 27 mm behind the side view's: slid forward, fading out round the corner
        self.cover_plan = sorted((x + 27.0 * min(1.0, max(0.0, (-76.0 - x) / 61.0)), y) for x, y in cover)
        self.plan = [tuple(p) for p in b["plan_cab"]]
        self.half = b["half_width"]

    def cover_hi(self, x):
        return interp(self.rear_hi, x) if x < -30 else interp(self.cover_top, x)

    def cover_lo(self, x):
        return interp(self.rear_lo, x) if x < -58 else interp(self.bottom, x)

    def cover_w(self, x):
        """The cover's half width; ahead of its drawn front end it runs into the cab's side, 3 mm proud of it at JOIN."""
        end = self.cover_plan[-1]
        if x > end[0]:
            return interp([end, (JOIN, self.cab_y(JOIN, 1500.0) + 3.0)], x)
        return interp(self.cover_plan, x)

    def ear(self, z):
        """The cab's rear-most line (its rear corners) at a height: the plan's corner low down, the side view's leaning pillar
        above the cover."""
        if z >= 2254:
            return interp(self.pillar + [(2715.0, 905.0)], z)
        return interp([(1900.0, 676.0), (2254.0, interp(self.pillar, 2254.0))], z)

    def cab_scale(self, z):
        k = self.half["roof"] / self.half["cab"]   # the roof's outline against the cab's: the sides lean in
        return interp([(1000.0, 0.975), (1040.0, 1.0), (1880.0, 1.0), (2715.0, k)], z)

    def cab_plan(self, tol):
        p = [(self.plan[0][0], 0.0)] + self.plan + [(self.plan[-1][0], 0.0)]
        return rdp(p, tol)

    def cab_rings(self, zs, tol):
        plan = self.cab_plan(tol)
        x0, x1 = min(x for x, _ in plan), max(x for x, _ in plan)
        rings = []
        for z in zs:
            xe, xf, k = self.ear(z), interp(self.front, z), self.cab_scale(z)
            rings.append([(xe + (x - x0) / (x1 - x0) * (xf - xe), y * k, float(z)) for x, y in plan])
        return rings

    def cab_ring(self, z, tol=5.0):
        """The cab's outline at a height: [(x, y)] from the front's centre round the right side to the rear's centre."""
        plan = self.cab_plan(tol)
        x0, x1 = min(x for x, _ in plan), max(x for x, _ in plan)
        xe, xf, k = self.ear(z), interp(self.front, z), self.cab_scale(z)
        return [(xe + (x - x0) / (x1 - x0) * (xf - xe), y * k) for x, y in plan]

    def cab_y(self, x, z):
        """The cab's side (its half width) at a point of the side view."""
        return interp(sorted(self.cab_ring(z)), x)

    def cab_x(self, y, z):
        """The cab's front at a distance y from the centreline, at height z."""
        ring = self.cab_ring(z)
        k = max(range(len(ring)), key=lambda i: ring[i][1])
        return interp(sorted((b, a) for a, b in ring[:k + 1]), abs(y))

    def cover_ring(self, x, arc):
        zl, zh, w = self.cover_lo(x), self.cover_hi(x), self.cover_w(x)
        h = zh - zl
        r, c, rb = min(360.0, 0.45 * h, 0.5 * w), min(30.0, 0.1 * h), min(70.0, 0.2 * h)
        zc = zh - c - r
        pts = [(0.0, zl), (w - rb, zl), (w, zl + rb)]
        for k in range(arc + 1):
            t = 0.5 * math.pi * k / arc
            pts.append((w - r + r * math.cos(t), zc + r * math.sin(t)))
        pts.append((0.0, zh))
        return [(float(x), y, z) for y, z in pts]

    def cover_y(self, x):
        """The cover's flank (its upright wall, below the shoulder) at x."""
        return self.cover_w(x)


def vsub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def newell(pts):
    n = [0.0, 0.0, 0.0]
    for a, b in zip(pts, pts[1:] + pts[:1]):
        n[0] += (a[1] - b[1]) * (a[2] + b[2])
        n[1] += (a[2] - b[2]) * (a[0] + b[0])
        n[2] += (a[0] - b[0]) * (a[1] + b[1])
    return n


def face(pts, key, centre, paint=True):
    """A shell face, its normal turned away from the shell's centre. Points closer than 0.01 mm are one."""
    out = []
    for p in pts:
        if not out or max(abs(p[i] - out[-1][i]) for i in range(3)) > 0.01:
            out.append(p)
    if len(out) > 1 and max(abs(out[0][i] - out[-1][i]) for i in range(3)) <= 0.01:
        out.pop()
    if len(out) < 3:
        return None
    n = newell(out)
    c = [sum(p[i] for p in out) / len(out) for i in range(3)]
    if sum(n[i] * (c[i] - centre[i]) for i in range(3)) < 0:
        n = [-v for v in n]
    if max(abs(v) for v in n) < 1e-6:
        return None
    return {"pts": out, "key": key, "n": tuple(n), "paint": paint}


def loft(rings, key, centre, paint=True):
    out = []
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(len(r0) - 1):
            out.append(face([r0[i], r0[i + 1], r1[i + 1], r1[i]], key, centre, paint))
    return [f for f in out if f]


def cab_faces(B, lod):
    centre = (1700.0, 0.0, 1850.0)
    rings = B.cab_rings(CAB_Z[lod], TOL[lod])
    out = loft(rings, "red", centre)
    top, low = rings[-1], rings[0]
    cx = 0.5 * (top[0][0] + top[-1][0])
    edge = [(cx + (x - cx) * 0.975, y * 0.94) for x, y, _ in top]
    inset = [(x, y, interp(B.roof, x) - 14.0) for x, y in edge]
    crown = [(x, 0.0, interp(B.roof, x)) for x, _ in edge]
    out += loft([top, inset], "roof", centre)
    out += loft([inset, crown], "roof", centre, paint=False)
    out += loft([low, [(x, 0.0, z) for x, _, z in low]], "charcoal", centre, paint=False)
    return [f for f in out if f]


def cover_faces(B, lod):
    centre = (350.0, 0.0, 1550.0)
    rings = [B.cover_ring(x, ARC[lod]) for x in COVER_X[lod]]
    out = loft(rings, "red", centre)
    out.append(face(rings[0], "charcoal", centre, paint=False))   # the rear end, edge-on in the side view
    return [f for f in out if f]


# ---------------------------------------------------------------------------------------------------------------
# paint: the side view's outlines cut into the shells
def lettering(side, text="800", w=168.0, h=220.0, t=52.0, c=44.0, gap=34.0, lean=0.2):
    """The white 800 behind the door's seam, along the colour split and rising toward the rear, heavy and leaning as
    photographed; it reads left to right from outside on both sides (side +1: the machine's right, where forward is the
    reader's right)."""
    run_ = len(text) * w + (len(text) - 1) * gap
    front = (1150.0, 1597.0)
    rear = (front[0] - 0.9655 * run_, front[1] + 0.2605 * run_)
    a, b = (rear, front) if side > 0 else (front, rear)
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    e = ((b[0] - a[0]) / d, (b[1] - a[1]) / d)
    up = (-e[1], e[0]) if e[0] > 0 else (e[1], -e[0])
    regs, s0 = [], 0.0
    for ch in text:
        outer, holes = glyph(ch, w, h, t, c)
        put = lambda q: (a[0] + e[0] * (s0 + q[0] + lean * q[1]) + up[0] * q[1], a[1] + e[1] * (s0 + q[0] + lean * q[1]) + up[1] * q[1])
        regs += [("red", [put(q) for q in hl]) for hl in holes]
        regs.append(("white", [put(q) for q in outer]))
        s0 += w + gap
    return regs


# The shells' relief (mm along the shell's normal, negative set back): the glazing sits behind its black frame, the frame
# behind the red panels, the red panels proud of the charcoal lower body; the roof's brow stands out over the windshield.
LEVEL = {"glass": -52.0, "trim": -20.0, "seam": -20.0, "brow": 30.0, "pocket": -44.0, "recess": -88.0, "cap": 10.0, "port": 30.0,
         "vent": -46.0, "slot": -34.0, "charcoal": -30.0, "bezel": -18.0, "tail": -8.0}
MULLION = [(1698.0, 2630.0), (1742.0, 2630.0), (1797.0, 1860.0), (1753.0, 1860.0)]   # the door glass's divider (the sliding pane)
HANDLE = [(1962.0, 1322.0), (1978.0, 1306.0), (2182.0, 1306.0), (2198.0, 1322.0), (2198.0, 1368.0), (2182.0, 1384.0), (1978.0, 1384.0),
          (1962.0, 1368.0)]
TAIL = [(20.0, 1806.0), (262.0, 1762.0), (286.0, 1742.0), (262.0, 1716.0), (20.0, 1760.0)]   # the tail lamp, under the colour split
BEZEL = [(4.0, 1822.0), (268.0, 1774.0), (310.0, 1742.0), (268.0, 1702.0), (4.0, 1748.0)]
SLOTS = [[(40.0 + 62.0 * k, 1905.0 + 30.0 * k), (250.0 + 62.0 * k, 1862.0 + 30.0 * k), (262.0 + 62.0 * k, 1884.0 + 30.0 * k),
          (52.0 + 62.0 * k, 1927.0 + 30.0 * k)] for k in range(3)]   # the slanted slots in the cover's rear corner


def wall_key(a, b):
    """The colour of the step between two painted areas of different levels."""
    pair = {a, b}
    if pair <= {"red", "white", "roof"}:
        return "red"
    if "charcoal" in pair and pair <= {"red", "white", "charcoal"}:
        return "charcoal"
    if pair & {"cap", "port"}:
        return "cap"
    return "trim"


def regions(spec, lod, side, detail=True):
    """The side view's painted areas, first match wins: (style key, outline [(x, z)]). detail: with what is drawn on the
    flank only (the 800, the tail lamp, the vents, the side drum), left off the cab's faces inside the engine cover."""
    b = spec["body"]
    tol = TOL[lod]
    detail = detail and lod == 0
    R = lettering(side) if detail else []
    if detail:
        R += [("tail", TAIL), ("bezel", BEZEL), ("pocket", HANDLE)] + [("slot", q) for q in SLOTS]
    if lod == 0:
        R.append(("trim", MULLION))
    R += [("glass", rdp_closed(b["door_glass"], tol)), ("glass", rdp_closed(b["lower_glass"], tol))]
    edge = [tuple(p) for p in b["windshield_edge"]]
    R.append(("glass", rdp(edge, tol) + [(2950.0, edge[-1][1]), (2950.0, 2600.0), (edge[0][0], 2600.0)]))
    R.append(("trim", rdp_closed(b["frame_outer"], tol)))
    R.append(("brow", [(2215.0, 2490.0), (2700.0, 2490.0), (2700.0, 2800.0), (2180.0, 2800.0)]))   # the roof's black brow, its light bar
    if detail:
        seam = rdp([tuple(p) for p in b["door_line"]], tol)
        R.append(("seam", [(x - 7.0, z) for x, z in seam] + [(x + 7.0, z) for x, z in reversed(seam)]))   # the door's rear seam
        R.append(("port", rdp_closed(b["scoop"]["port"], tol)))    # the side drum: its end cap and boss, then its recess
        R.append(("cap", rdp_closed(b["scoop"]["mouth"], tol)))
        body = [tuple(p) for p in b["scoop"]["body"]]   # its lip, then the recess: the recess is the part from the lip's front end
        R.append(("recess", rdp_closed(body[near(body, (872, 1176)):], tol)))
        R.append(("vent", rdp_closed(b["vent"][1], tol)))          # the cover's vent on each flank
    split = rdp([tuple(p) for p in b["split"]], tol)
    R.append(("charcoal", split + [(split[-1][0], 700.0), (-400.0, 700.0), (-400.0, split[0][1])]))
    return [region(key, poly) for key, poly in R]


def rear_regions(faces):
    """The cab's rear window over the engine cover, in the rear view (y, z): glazing in a black frame, as photographed."""
    half = min(840.0, max(abs(q[1]) for f in faces for q in f["pts"]) - 110.0)
    z0, z1, c = 2318.0, 2596.0, 46.0

    def pane(grow):
        h, lo, hi, k = half + grow, z0 - grow, z1 + grow, c + 0.4 * grow
        return [(-h + k, lo), (h - k, lo), (h, lo + k), (h, hi - k), (h - k, hi), (-h + k, hi), (-h, hi - k), (-h, lo + k)]
    return [region("glass", pane(0.0)), region("trim", pane(52.0))]


def unit(n):
    d = math.sqrt(sum(v * v for v in n)) or 1e-12
    return tuple(v / d for v in n)


def shells(mb, spec, B, st, lod):
    cab, cover = cab_faces(B, lod), cover_faces(B, lod)
    rear = [f for f in cab if f["paint"] and unit(f["n"])[0] < -0.8] if lod < 2 else []
    inside_ = [f for f in cab if not any(f is r for r in rear) and f["paint"] and max(q[0] for q in f["pts"]) <= JOIN + 2.0
               and max(q[2] for q in f["pts"]) <= 2260.0]   # the cab's faces inside the cover
    rest = [f for f in cab + cover if not any(f is r for r in rear + inside_)]
    back = paint(rear, rear_regions(rear), cuts=True, proj=lambda q: (q[1], q[2])) if rear else []
    for side in (1, -1):
        pieces = paint(rest, regions(spec, lod, side), cuts=lod < 2) + back + paint(inside_, regions(spec, lod, side, False), cuts=lod < 2)
        if lod == 0:
            pieces, walls = kit.relief(pieces, LEVEL, wall_key)
            pieces += walls
        emit(mb, pieces, st, side)


def scoop_vanes(mb, spec, B, st, proud=-6.0, half=19.0, base=-90.0, foot=46.0):
    """The side drum's ribs on the cover's flank: fat chamfered rings standing out of the dark recess, both sides."""
    for vane in spec["body"]["scoop"]["vanes"]:
        line = rdp([tuple(p) for p in vane], 7.0)
        for (x0, z0), (x1, z1) in zip(line, line[1:]):
            d = math.hypot(x1 - x0, z1 - z0) or 1e-9
            nx, nz = -(z1 - z0) / d * half, (x1 - x0) / d * half
            for side in (1, -1):
                def at(x, z, out):
                    return P((x, side * (B.cover_y(x) + out), z))
                k = foot / half
                a, b, c, e = (x0 - nx, z0 - nz), (x1 - nx, z1 - nz), (x1 + nx, z1 + nz), (x0 + nx, z0 + nz)
                a0, b0, c0, e0 = (x0 - k * nx, z0 - k * nz), (x1 - k * nx, z1 - k * nz), (x1 + k * nx, z1 + k * nz), (x0 + k * nx, z0 + k * nz)
                prims.quad(mb, [at(*a, proud), at(*b, proud), at(*c, proud), at(*e, proud)], st["rim"], (0.0, float(side), 0.0))
                prims.quad(mb, [at(*a0, base), at(*b0, base), at(*b, proud), at(*a, proud)], st["rim"], (-nx, 0.4 * side * half, -nz))
                prims.quad(mb, [at(*e0, base), at(*c0, base), at(*c, proud), at(*e, proud)], st["rim"], (nx, 0.4 * side * half, nz))


# ---------------------------------------------------------------------------------------------------------------
# tracks and wheels
def offset_in(loop, d):
    """A closed (x, z) loop moved d toward its inside."""
    s = 1.0 if area2(loop) > 0 else -1.0
    out = []
    n = len(loop)
    for i in range(n):
        (x0, z0), (x1, z1), (x2, z2) = loop[i - 1], loop[i], loop[(i + 1) % n]
        ax, az = x1 - x0, z1 - z0
        bx, bz = x2 - x1, z2 - z1
        la, lb = math.hypot(ax, az) or 1e-9, math.hypot(bx, bz) or 1e-9
        nx, nz = -az / la - bz / lb, ax / la + bx / lb
        ln = math.hypot(nx, nz) or 1e-9
        out.append((x1 + s * d * nx / ln, z1 + s * d * nz / ln))
    return out


def belts(mb, loop, st, side, lod):
    """The rubber belts round the loop (its outer face as measured): six with gaps up close, one band at LOD1."""
    inner = offset_in(loop, BELT_T)
    cx, cz = sum(p[0] for p in loop) / len(loop), sum(p[1] for p in loop) / len(loop)
    spans = [(489.0 + 277.0 * k, 489.0 + 277.0 * k + BELT_W) for k in range(6)] if lod == 0 else [(489.0, 2089.0)]
    n = len(loop)
    for y0, y1 in spans:
        for i in range(n):
            j = (i + 1) % n
            for line, sign in ((loop, 1.0), (inner, -1.0)):
                (xa, za), (xb, zb) = line[i], line[j]
                out = (sign * (0.5 * (xa + xb) - cx), 0.0, sign * (0.5 * (za + zb) - cz))
                prims.quad(mb, [P((xa, side * y0, za)), P((xb, side * y0, zb)), P((xb, side * y1, zb)), P((xa, side * y1, za))], st["belt"], out)


def grouser_sections(run_):
    """Each grouser bar's section in the side view: its foot plate with its spike on the outer edge (nine points)."""
    plates, spikes = [[tuple(p) for p in q] for q in run_["plates"]], [[tuple(p) for p in q] for q in run_["spikes"]]
    out = []
    for sp in spikes:
        base = (0.5 * (sp[0][0] + sp[-1][0]), 0.5 * (sp[0][1] + sp[-1][1]))
        pl = min(plates, key=lambda q: (sum(p[0] for p in q) / len(q) - base[0]) ** 2 + (sum(p[1] for p in q) / len(q) - base[1]) ** 2)
        pl = pl[:-1] if pl[0] == pl[-1] else pl
        k = min(range(len(pl)), key=lambda i: (0.5 * (pl[i][0] + pl[(i + 1) % len(pl)][0]) - base[0]) ** 2
                + (0.5 * (pl[i][1] + pl[(i + 1) % len(pl)][1]) - base[1]) ** 2)   # the plate's edge under the spike
        q1, q2 = pl[k], pl[(k + 1) % len(pl)]
        rest = [pl[(k + 2 + i) % len(pl)] for i in range(len(pl) - 2)]
        d = lambda u, v: (u[0] - v[0]) ** 2 + (u[1] - v[1]) ** 2
        s = sp if d(sp[0], q1) < d(sp[-1], q1) else sp[::-1]
        out.append({"plate": [q1, q2] + rest, "spike": s, "foot": rest})
    return out


def roll_steps(sections, belt):
    """How each grouser bar rolls: the rigid move in the side view that carries it to the next bar's place round the
    loop, the way the track runs when the machine drives forward (the ground run goes back). One (turn, (cx, cz),
    (tx, tz)) a bar, mm and radians: a point p goes to R(turn)(p - c) + t. Fitted to each pair's foot plates (their
    four corners, taken from the spike's edge on, wound one way), so a bar lands on its neighbour to under a
    millimetre however unevenly the bars were traced."""
    def canon(g):
        q = [tuple(p) for p in g["plate"]]
        return q if area2(q) > 0 else [q[1], q[0]] + q[:1:-1]
    def centre(q):
        return (sum(p[0] for p in q) / len(q), sum(p[1] for p in q) / len(q))
    legs, total = [], 0.0
    for i in range(len(belt)):
        a, b = belt[i], belt[(i + 1) % len(belt)]
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        if d > 1e-9:
            legs.append((a, b, total, d))
            total += d
    def along(p):
        best = None
        for a, b, s0, d in legs:
            k = max(0.0, min(1.0, ((p[0] - a[0]) * (b[0] - a[0]) + (p[1] - a[1]) * (b[1] - a[1])) / (d * d)))
            e = math.hypot(p[0] - a[0] - k * (b[0] - a[0]), p[1] - a[1] - k * (b[1] - a[1]))
            if best is None or e < best[0]:
                best = (e, s0 + k * d)
        return best[1]
    plates = [canon(g) for g in sections]
    mids = [centre(q) for q in plates]
    order = sorted(range(len(sections)), key=lambda i: along(mids[i]))
    low = min(range(len(order)), key=lambda k: (mids[order[k]][1], abs(mids[order[k]][0])))   # a bar on the ground run
    if mids[order[(low + 1) % len(order)]][0] > mids[order[low]][0]:
        order.reverse()
    steps = [None] * len(sections)
    for k, i in enumerate(order):
        j = order[(k + 1) % len(order)]
        a, b, ca, cb = plates[i], plates[j], mids[i], mids[j]
        cross = sum((p[0] - ca[0]) * (q[1] - cb[1]) - (p[1] - ca[1]) * (q[0] - cb[0]) for p, q in zip(a, b))
        dot = sum((p[0] - ca[0]) * (q[0] - cb[0]) + (p[1] - ca[1]) * (q[1] - cb[1]) for p, q in zip(a, b))
        turn = math.atan2(cross, dot)
        c, s = math.cos(turn), math.sin(turn)
        off = max(math.hypot(c * (p[0] - ca[0]) - s * (p[1] - ca[1]) + cb[0] - q[0], s * (p[0] - ca[0]) + c * (p[1] - ca[1]) + cb[1] - q[1])
                  for p, q in zip(a, b))
        assert off < 3.0, f"grouser bar {i} lands {off:.1f} mm off bar {j}"
        steps[i] = (turn, ca, cb)
    return steps


def grousers(mb, sections, y, st, side, lod, steps):
    y0, y1 = y
    for g, (turn, c, t) in zip(sections, steps):
        first = len(mb.verts)
        ct, sn = math.cos(turn), math.sin(turn)

        def step(p, ct=ct, sn=sn, c=c, t=t):
            x, z = p[0] / MM - c[0], p[2] / MM - c[1]
            return ((ct * x - sn * z + t[0]) * MM - p[0], (sn * x + ct * z + t[1]) * MM - p[2], turn)
        s = g["spike"]
        if lod == 0:
            m = len(s) // 2
            poly = [g["plate"][0]] + [s[0], s[m // 2], s[m], s[m + (len(s) - 1 - m) // 2], s[-1]] + g["plate"][1:]
        else:
            poly = [g["foot"][-1], s[len(s) // 2], g["foot"][0]]
        clean = [poly[0]]
        for p in poly[1:]:
            if p != clean[-1]:
                clean.append(p)
        prims.prism(mb, [(p[0] * MM, p[1] * MM) for p in clean], (0.0, side * y0 * MM, 0.0), U, W, (0.0, float(side), 0.0),
                    (y1 - y0) * MM, st["bar"], caps=(False, True))
        mb.set_roll(first, step)


def wheel(mb, at, st, side, sides, r):
    """A road wheel or the idler: a black rim and tyre turned about the axle, a hub in the middle."""
    c = P((at[0], side * WHEEL_Y, at[1]))
    t, g, h = r["tyre_r"] * MM, r["ring_r"] * MM, r["hub_r"] * MM
    o = float(side)   # the profile's heights run outward
    if sides >= 12:   # a tyre on a dished rim, a bright cap on its hub
        tyre = [(g, -0.088), (t - 0.024, -0.100), (t, -0.075), (t, 0.075), (t - 0.024, 0.100), (g, 0.088)]
        prims.lathe(mb, c, (0.0, o, 0.0), tyre, sides, st["rubber"], closed=False)
        prims.lathe(mb, c, (0.0, o, 0.0), [(g, 0.088), (g - 0.016, 0.034), (h + 0.022, 0.022), (h, 0.070)], sides, st["rim"], closed=False, side=1)
        prims.lathe(mb, c, (0.0, o, 0.0), [(g, -0.088), (h, -0.060)], sides, st["rim"], closed=False, side=-1)
        prims.cylinder(mb, (c[0], c[1] + o * 0.060, c[2]), (c[0], c[1] + o * 0.092, c[2]), 0.62 * h, 8, st["alu"], caps=(False, True))
        prims.cylinder(mb, (c[0], c[1] - o * 0.070, c[2]), (c[0], c[1] + o * 0.070, c[2]), h, max(6, sides - 4), st["rim"], caps=(True, True))
    else:
        prof = [(h, -0.060), (t, -0.085), (t, 0.085), (h, 0.040)]
        prims.lathe(mb, c, (0.0, o, 0.0), prof, sides, st["rubber"], closed=True)
        prims.cylinder(mb, (c[0], c[1] - o * 0.070, c[2]), (c[0], c[1] + o * 0.075, c[2]), h, max(6, sides - 4), st["rim"])


def sprocket_outline(sp, c, per):
    """The sprocket's toothed outline, the measured teeth folded onto one and repeated, so it is true about its axle:
    [(angle, radius)]."""
    n = sp["teeth"]
    pitch = 2.0 * math.pi / n
    bins = [[] for _ in range(per)]
    for x, z in sp["outline"]:
        a = math.atan2(z - c[1], x - c[0]) % pitch
        bins[min(per - 1, int(a / pitch * per))].append(math.hypot(x - c[0], z - c[1]))
    prof = [sum(q) / len(q) if q else sp["root_r"] for q in bins]
    return [((j + (k + 0.5) / per) * pitch, prof[k]) for j in range(n) for k in range(per)]


def sprocket(mb, at, sp, st, side, lod):
    c = P((at[0], side * WHEEL_Y, at[1]))
    o = float(side)
    if lod > 0:
        prims.cylinder(mb, (c[0], c[1] - o * 0.040, c[2]), (c[0], c[1] + o * 0.040, c[2]), 0.5 * (sp["tip_r"] + sp["root_r"]) * MM, 10, st["steel"])
        return
    ring = sprocket_outline(sp, at, 5)
    hub, t = sp["hub_r"], 32.0
    n = len(ring)
    pt = lambda a, r, y: P((at[0] + r * math.cos(a), side * (WHEEL_Y + y), at[1] + r * math.sin(a)))
    for i in range(n):
        (a0, r0), (a1, r1) = ring[i], ring[(i + 1) % n]
        if a1 < a0:
            a1 += 2.0 * math.pi
        am = 0.5 * (a0 + a1)
        for y in (-t, t):
            prims.quad(mb, [pt(a0, r0, y), pt(a1, r1, y), pt(a1, hub, y), pt(a0, hub, y)], st["steel"], (0.0, side * y, 0.0))
        prims.quad(mb, [pt(a0, r0, -t), pt(a1, r1, -t), pt(a1, r1, t), pt(a0, r0, t)], st["steel"], (math.cos(am), 0.0, math.sin(am)))
    prof = [(sp["bore_r"] * MM, -0.065), (hub * MM, -0.065), (hub * MM, 0.065), (sp["bore_r"] * MM, 0.065)]
    prims.lathe(mb, c, (0.0, o, 0.0), prof, 12, st["rim"], closed=True)


def wheel_names(run_):
    ws = sorted(run_["wheels"], key=lambda w: w["x"])
    names, k = [], 0
    for i, w in enumerate(ws):
        if i == 0:
            names.append(("sprocket", w))
        elif i == len(ws) - 1:
            names.append(("idler", w))
        else:
            k += 1
            names.append((f"wheel{k}", w))
    return names


def running(mb, parts, pivots, spec, st, lod):
    """Both tracks with their wheels; LOD0 and LOD1 (wheels as spinning parts)."""
    r = spec["running"]
    loop = rdp_closed(r["belt"], 4.0 if lod == 0 else 14.0)
    sections = grouser_sections(r)
    assert len(sections) == r["grousers"]["per_track"], "56 grouser bars a track"
    names = wheel_names(r)
    assert len(names) == 7, "five road wheels, an idler and a sprocket a side"
    steps = roll_steps(sections, [tuple(p) for p in r["belt"]])
    for side in (1, -1):
        belts(mb, loop, st, side, lod)
        # the bars are a part of their own a side, standing still on a pivot that never turns: the game rolls them
        # round the track by each vertex's roll (LiftStructure.shader's _TRACK_ROLL), one track apart from the other
        key = f"track_{'r' if side > 0 else 'l'}"
        parts[key] = MeshBuilder()
        grousers(parts[key], sections, r["track_y"], st, side, lod, steps)
        pivots[key] = {"pos": P((0.0, side * 0.5 * (r["track_y"][0] + r["track_y"][1]), 0.0)), "axis": V, "fixed": True, "hinge": True}
        for name, w in names:
            part = MeshBuilder()
            at = (w["x"], w["z"])
            if name == "sprocket":
                sprocket(part, at, r["sprocket"], st, side, lod)
            else:
                wheel(part, at, st, side, WHEEL_SIDES[lod], r["road_wheel"])
            key = f"{name}_{'r' if side > 0 else 'l'}"
            parts[key] = part
            pivots[key] = {"pos": P((w["x"], side * WHEEL_Y, w["z"])), "axis": V, "spin": True}
            if lod == 0:   # the stub axle from the hull, on its trailing arm
                prims.cylinder(mb, P((w["x"], side * (HULL_Y - 20.0), w["z"])), P((w["x"], side * (WHEEL_Y - 60.0), w["z"])), 0.055, 6,
                               st["steel"], caps=(False, False))
                if name.startswith("wheel"):
                    arm = [(w["x"] - 360.0, 455.0), (w["x"] - 360.0, 575.0), (w["x"] - 40.0, w["z"] + 78.0), (w["x"] + 62.0, w["z"] + 40.0),
                           (w["x"] + 62.0, w["z"] - 50.0), (w["x"] - 40.0, w["z"] - 72.0)]
                    y0, y1 = sorted((side * (HULL_Y - 6.0), side * (HULL_Y + 64.0)))
                    kit.slab_side(mb, arm, y0, y1, st["steel"])
        if lod == 0:
            y0, y1 = sorted((side * (HULL_Y - 6.0), side * (HULL_Y + 38.0)))
            kit.box(mb, (-2150.0, y0, 600.0), (2380.0, y1, 720.0), st["steel"])


# ---------------------------------------------------------------------------------------------------------------
# hull, deck, fenders and fittings
def hull(mb, spec, st):
    poly = [(-2300, 560), (-2170, 370), (2330, 370), (2647, 936), (2612, 922), (2301, 999), (-193, 1110), (-193, 1265), (-1571, 1317),
            (-2300, 1345)]
    prims.prism(mb, [(x * MM, z * MM) for x, z in poly], (0.0, -HULL_Y * MM, 0.0), U, W, V, 2 * HULL_Y * MM, st["hull"])


def deck_line(d):
    s = [tuple(p) for p in d["slab"]]
    top = sorted([s[2], s[3]])        # the deck's top line, front edge to rear
    under = sorted([s[0], s[1]])
    return top, under


def deck(mb, spec, st, lod):
    d = spec["deck"]
    top, under = deck_line(d)
    plan = [tuple(p) for p in d["plan"]]
    x_front, x_rear = max(p[0] for p in plan), min(p[0] for p in plan)
    notch = max(p[0] for p in plan if abs(p[1]) < 1.0)                 # the hitch notch's front edge, on the centreline
    y_out = max(p[1] for p in plan)
    y_in = min(abs(p[1]) for p in plan if p[0] < notch - 1 and abs(p[1]) > 1.0)
    zt = lambda x: top[0][1] + (top[1][1] - top[0][1]) * (x - top[0][0]) / (top[1][0] - top[0][0])
    zu = lambda x: under[0][1] + (under[1][1] - under[0][1]) * (x - under[0][0]) / (under[1][0] - under[0][0])
    def slab(x0, x1, y0, y1):
        poly = [(x0 * MM, zu(x0) * MM), (x0 * MM, zt(x0) * MM), (x1 * MM, zt(x1) * MM), (x1 * MM, zu(x1) * MM)]
        prims.prism(mb, poly, (0.0, y0 * MM, 0.0), U, W, V, (y1 - y0) * MM, st["deck"])
    slab(x_front, notch, -y_out, y_out)
    if lod < 2:
        slab(notch, x_rear, y_in, y_out)
        slab(notch, x_rear, -y_out, -y_in)
    else:
        slab(notch, x_rear, -y_out, y_out)
    return zt


def cage(mb, spec, st):
    """The deck's cage rail: a hooped tube a side with three leaning posts, and a cross rail at the front."""
    d = spec["deck"]
    rail = [tuple(p) for p in d["rail"]]
    outer = rdp(rail[:near(rail, (-219, 1351)) + 1], 9.0)
    y = d["y"][1] - 28.0 if isinstance(d["y"], (list, tuple)) else 937.0
    top = max(outer, key=lambda p: p[1])
    front = max(outer, key=lambda p: p[0] + 0.2 * p[1])
    (xa, za), (xb, zb) = outer[0], outer[-1]
    base = lambda x: za + (zb - za) * (x - xa) / (xb - xa)
    mid = [(x + (60.0 if x < -1300.0 else -40.0), base(x) + 0.5 * (z - base(x))) for x, z in outer[1:-1]]   # the rail half way up
    for side in (1, -1):
        prims.tube_path(mb, [P((x, side * y, z)) for x, z in outer], 0.030, 6, st["black"])
        prims.tube_path(mb, [P((x, side * y, z)) for x, z in mid], 0.020, 4, st["black"])
        for post in d["posts"]:
            prims.tube_path(mb, [P((x, side * y, z)) for x, z in post], 0.023, 5, st["black"])
    prims.tube_path(mb, [P((front[0], -y, front[1])), P((front[0], y, front[1]))], 0.030, 6, st["black"], caps=False)
    zf = 0.5 * (base(front[0]) + front[1])
    prims.tube_path(mb, [P((front[0] - 14.0, -y, zf)), P((front[0] - 14.0, y, zf))], 0.020, 4, st["black"], caps=False)
    # on the deck behind the winch: the tool box and a low tank (photographs)
    kit.box(mb, (-1920.0, -430.0, 1380.0), (-1450.0, 250.0, 1640.0), st["black"], skip=("-2",))
    kit.box(mb, (-1890.0, -400.0, 1640.0), (-1480.0, 220.0, 1662.0), st["matte"].but(group=None), skip=("-2",))
    kit.box(mb, (-1900.0, 330.0, 1380.0), (-1520.0, 700.0, 1560.0), st["hull"].but(snow=1.0), skip=("-2",))


def span(poly, x):
    ys = []
    for (x0, y0), (x1, y1) in zip(poly, poly[1:] + poly[:1]):
        if (x0 - x) * (x1 - x) <= 0 and x0 != x1:
            ys.append(y0 + (y1 - y0) * (x - x0) / (x1 - x0))
    return (min(ys), max(ys)) if len(ys) >= 2 and max(ys) - min(ys) > 1.0 else None


def fenders(mb, spec, st, lod):
    """The rear fenders: the plan's outline under the side view's top line, 25 mm thick."""
    d = spec["deck"]
    plan = [tuple(p) for p in d["flap_plan"]]
    side_ = [tuple(p) for p in d["flap_side"]]
    i, j = near(side_, (-1517, 1204)), near(side_, (-2767, 954))
    top = by(side_[min(i, j):max(i, j) + 1] if abs(i - j) < len(side_) // 2 + 2 else side_[max(i, j):] + side_[:min(i, j) + 1], 0)
    xs = (-1540, -1594, -1650, -1666, -1840, -2037, -2290, -2382, -2447, -2509, -2567, -2621, -2673, -2722, -2765) if lod == 0 else \
         (-1540, -1666, -2037, -2382, -2509, -2621, -2765) if lod == 1 else (-1666, -2382, -2765)
    rows = []
    for x in xs:
        s = span(plan, x)
        if s:
            rows.append((float(x), s[0], s[1], interp(top, x)))
    for side in (1, -1):
        for (x0, a0, b0, z0), (x1, a1, b1, z1) in zip(rows, rows[1:]):
            up = (0.3 if z1 < z0 else 0.0, 0.0, 1.0)
            for dz, sign in ((0.0, 1.0), (-25.0, -1.0)):
                q = [P((x0, side * a0, z0 + dz)), P((x0, side * b0, z0 + dz)), P((x1, side * b1, z1 + dz)), P((x1, side * a1, z1 + dz))]
                prims.quad(mb, q, st["deck"], tuple(sign * v for v in up))
            for y0, y1, out in ((b0, b1, 1.0), (a0, a1, -1.0)):   # its outer and inner edges
                prims.quad(mb, [P((x0, side * y0, z0)), P((x1, side * y1, z1)), P((x1, side * y1, z1 - 25.0)), P((x0, side * y0, z0 - 25.0))],
                           st["deck"], (0.0, side * out, 0.0))
        x, a_, b_, z = rows[-1]
        prims.quad(mb, [P((x, side * a_, z)), P((x, side * b_, z)), P((x, side * b_, z - 25.0)), P((x, side * a_, z - 25.0))], st["deck"], (-1.0, 0.0, 0.0))


def exhaust(mb, spec, B, st):
    """The short exhaust behind the cab (no tall stack): on the left shoulder a slash-cut black horn out of a bright
    perforated shield with two round caps beside it; on the right a single perforated stack with its horn (photographs)."""
    e = spec["exhaust"]
    box = [tuple(p) for p in e["side"][0]] + [tuple(p) for p in e["side"][2][1:]]
    xs, zs = [p[0] for p in box], [p[1] for p in box]
    ys = [p[1] for p in e["pipe"]]
    y0, y1 = min(ys) - 36.0, max(ys) + 36.0
    poly = [(min(xs), min(zs) - 60.0), (min(xs), 2406.0), (617.0, max(zs)), (max(xs), max(zs)), (max(xs), min(zs) - 60.0)]
    prims.prism(mb, [(x * MM, z * MM) for x, z in poly], (0.0, y0 * MM, 0.0), U, W, V, (y1 - y0) * MM, st["perf"])
    tip = [tuple(p) for p in e["side"][1]]
    yc = 0.5 * (min(ys) + max(ys))
    a, b = (0.5 * (tip[0][0] + tip[3][0]), 0.5 * (tip[0][1] + tip[3][1])), (0.5 * (tip[1][0] + tip[2][0]), 0.5 * (tip[1][1] + tip[2][1]))
    prims.cylinder(mb, P((a[0], yc, a[1] - 40.0)), P((b[0], yc, b[1])), 0.062, 10, st["black"], r1=0.082)
    for ring in e["rounds"]:   # the two round caps beside it, on their plate
        cx, cy = sum(p[0] for p in ring) / len(ring), sum(p[1] for p in ring) / len(ring)
        z = B.cover_hi(cx) - 60.0
        prims.cylinder(mb, P((cx, cy, z)), P((cx, cy, z + 110.0)), 0.064, 8, st["silver"], caps=(False, True))
    # the right side's stack: a perforated tube, its horn leaning out and back
    sx, sy = 300.0, 1010.0
    z = B.cover_hi(sx) - 150.0
    prims.cylinder(mb, P((sx, sy, z)), P((sx, sy, z + 420.0)), 0.094, 10, st["perf"], caps=(False, True))
    prims.cylinder(mb, P((sx, sy, z + 400.0)), P((sx - 120.0, sy + 40.0, z + 640.0)), 0.060, 10, st["black"], r1=0.084)


def lamp(mb, at, aim, r, st, sides=10, deep=0.030):
    """A round lamp: a black bezel with its lens set a little proud of the bezel's face (at: the bezel's back, lift m)."""
    face = [at[i] + aim[i] * deep for i in range(3)]
    prims.cylinder(mb, at, face, r, sides, st["black"], caps=(False, True))
    lens = prims.vec([face[i] + aim[i] * 0.004 for i in range(3)])
    mb.face(mb.verts_lift(prims.ring_points(lens, prims.vec(aim), 0.74 * r, sides, math.pi / sides)), st["lens"].but(smooth=False), tuple(aim))


def visor(mb, B, st, lod, z0=2606.0, z1=2676.0, out=125.0):
    """The roof's black brow over the windshield: a visor following the cab's front, both sides at once."""
    ring = [q for q in B.cab_ring(z0, 14.0 if lod == 0 else 40.0)]
    k = next(i for i, q in enumerate(ring) if q[1] > 1090.0)
    ring = ring[:k + 1]
    pts = []
    for i, (x, y) in enumerate(ring):
        (xa, ya), (xb, yb) = ring[max(0, i - 1)], ring[min(len(ring) - 1, i + 1)]
        if i == 0:
            ya = -yb
            xa = xb
        d = math.hypot(xb - xa, yb - ya) or 1e-9
        n = ((yb - ya) / d, -(xb - xa) / d)
        f = out * (1.0 if y < 800.0 else max(0.25, (1090.0 - y) / 290.0))   # it runs out into the corner
        pts.append(((x - 30.0 * n[0], y - 30.0 * n[1]), (x + f * n[0], y + f * n[1]), n))
    for side in (1, -1):
        for (i0, o0, n0), (i1, o1, n1) in zip(pts, pts[1:]):
            q = lambda v, z: P((v[0], side * v[1], z))
            prims.quad(mb, [q(i0, z1), q(o0, z1 - 14.0), q(o1, z1 - 14.0), q(i1, z1)], st["black"], W)
            prims.quad(mb, [q(i0, z0), q(o0, z0), q(o1, z0), q(i1, z0)], st["black"], (0.0, 0.0, -1.0))
            prims.quad(mb, [q(o0, z0), q(o1, z0), q(o1, z1 - 14.0), q(o0, z1 - 14.0)], st["black"], (n0[0], side * n0[1], 0.0))
        i_, o_, n_ = pts[-1]
        prims.quad(mb, [P((i_[0], side * i_[1], z0)), P((o_[0], side * o_[1], z0)), P((o_[0], side * o_[1], z1 - 14.0)), P((i_[0], side * i_[1], z1))],
                   st["black"], (-0.3, float(side), 0.0))


def roof_fittings(mb, spec, B, st, lod):
    """The roof's brow, its lamp pods (four round lamps each in their bezels), amber beacons on their bases, the hatch in
    its frame, and the mirrors on their arms (photographs)."""
    b = spec["body"]
    visor(mb, B, st, lod)
    for side in (1, -1):
        yaw = math.radians(16.0) * side
        fwd, across = (math.cos(yaw), -math.sin(yaw), 0.0), (math.sin(yaw), math.cos(yaw), 0.0)
        c = (2318.0, side * 790.0, 2706.0)
        prims.obox(mb, P(c), (fwd, across, W), (0.120, 0.300, 0.074), st["black"])
        for k in range(4):
            o = [c[i] + across[i] * (k - 1.5) * 138.0 + fwd[i] * 112.0 for i in range(3)]
            if lod == 0:
                lamp(mb, P(o), fwd, 0.063, st)
            else:
                prims.cylinder(mb, P(o), P([o[i] + fwd[i] * 22.0 for i in range(3)]), 0.050, 6, st["lens"], caps=(False, True))
        bx, by_ = b["beacon"]["at"][0], side * abs(b["beacon"]["at"][1])
        z0, r = interp(B.roof, bx) - 20.0, b["beacon"]["r"] * MM
        prims.cylinder(mb, P((bx, by_, z0)), P((bx, by_, z0 + 58.0)), r * 1.18, 10, st["black"], caps=(False, True))
        prims.cylinder(mb, P((bx, by_, z0 + 58.0)), P((bx, by_, b["beacon"]["top"])), r, 10, st["amber"], caps=(False, True), r1=0.72 * r)
        # the mirror: its glass leans in toward the cab; two arms from the cab's corner
        g = [tuple(p) for p in b["mirror"]["glass"]]
        mx, mz = 0.5 * (min(p[0] for p in g) + max(p[0] for p in g)), 0.5 * (min(p[1] for p in g) + max(p[1] for p in g))
        hz = 0.5 * (max(p[1] for p in g) - min(p[1] for p in g))
        my = side * 1490.0
        t = math.radians(30.0) * side
        ax0, ax1 = (math.cos(t), math.sin(t), 0.0), (-math.sin(t), math.cos(t), 0.0)
        prims.obox(mb, P((mx, my, mz)), (ax0, ax1, W), (0.040, 0.132, hz * MM), st["black"])
        if lod == 0:
            rc = [(mx, my, mz)[i] - ax0[i] * 43.0 for i in range(3)]   # the glass, on the face toward the driver
            prims.quad(mb, [P([rc[i] + sa * ax1[i] * 108.0 + sb * W[i] * (hz - 26.0) for i in range(3)])
                            for sa, sb in ((-1, -1), (1, -1), (1, 1), (-1, 1))], st["silver"], tuple(-v for v in ax0))
            low = [(2402, 1215, 1969), (2521, 1300, 2020), (2640, 1420, 2023), (mx, 1490, mz - hz + 20)]
            high = [(2344, 1150, 2620), (2490, 1250, 2620), (2640, 1420, 2542), (mx, 1490, mz + hz - 20)]
            for arm in (low, high):
                prims.tube_path(mb, [P((x, side * y, z)) for x, y, z in arm], 0.019, 5, st["black"])
        else:   # one straight arm, so the mirror doesn't float
            prims.tube_path(mb, [P((2380.0, side * 1190.0, mz + 40.0)), P((mx, my, mz + 40.0))], 0.019, 3, st["black"], caps=False)
        # two work lamps in a moulded pod on each rear corner of the roof, facing back (photographs)
        rx, ry, rz = 940.0, side * 1000.0, interp(B.roof, 940.0) - 58.0
        prims.box(mb, P((rx - 78.0, ry - 138.0, rz - 62.0)), P((rx + 60.0, ry + 138.0, rz + 62.0)), st["roof"].but(group=None))
        for k in (-1, 1) if lod == 0 else ():
            lamp(mb, P((rx - 78.0, ry + k * 66.0, rz)), (-1.0, 0.0, 0.0), 0.052, st, deep=0.016)
    if lod == 0:   # the search lamp on the roof's front, and a short aerial
        sx, sz = 2240.0, interp(B.roof, 2240.0)
        prims.cylinder(mb, P((sx, 0.0, sz - 10.0)), P((sx, 0.0, sz + 70.0)), 0.022, 6, st["black"], caps=(False, False))
        prims.cylinder(mb, P((sx - 60.0, 0.0, sz + 110.0)), P((sx + 60.0, 0.0, sz + 110.0)), 0.070, 8, st["black"], caps=(True, False))
        prims.cylinder(mb, P((sx + 60.0, 0.0, sz + 110.0)), P((sx + 66.0, 0.0, sz + 110.0)), 0.064, 8, st["lens"], caps=(False, True))
        ax, ay, az = 1120.0, -760.0, interp(B.roof, 1120.0) - 20.0
        prims.cylinder(mb, P((ax, ay, az)), P((ax, ay, az + 60.0)), 0.026, 6, st["black"], caps=(False, True))
        prims.cylinder(mb, P((ax, ay, az + 60.0)), P((ax - 30.0, ay, az + 380.0)), 0.009, 4, st["black"], caps=(False, True))
    h = [tuple(p) for p in b["hatch"]]
    x0, x1, y1 = min(p[0] for p in h), max(p[0] for p in h), max(p[1] for p in h)
    z = interp(B.roof, 0.5 * (x0 + x1))
    prims.box(mb, P((x0, -y1, z - 30.0)), P((x1, y1, z + 22.0)), st["glass"].but(group=None), skip=("-2",))
    if lod == 0:   # its frame
        prims.box(mb, P((x0 - 42.0, -y1 - 42.0, z - 30.0)), P((x1 + 42.0, y1 + 42.0, z + 8.0)), st["black"], skip=("-2",))


def cab_fittings(mb, spec, B, st):
    """What stands on the cab's skin up close (photographs): two parked wipers on the windshield, the louvres in the
    frame behind the door, the door's handle bar in its pocket, the aerial dome on the roof."""
    fo = [tuple(p) for p in spec["body"]["frame_outer"]]
    rear = sorted((z, x) for x, z in fo if x < 1300.0 and 1950.0 < z < 2700.0)
    for side in (1, -1):
        y = side * 310.0
        blade = [(B.cab_x(y, z) - 16.0, y, float(z)) for z in (1470, 1750, 2040, 2330)]
        prims.tube_path(mb, [P(q) for q in blade], 0.021, 4, st["black"])
        pivot = (B.cab_x(120.0, 1268.0) + 16.0, side * 120.0, 1268.0)
        prims.tube_path(mb, [P(pivot), P((B.cab_x(y, 1560.0) + 6.0, side * 262.0, 1560.0)), P((blade[2][0] + 14.0, y, 1930.0))], 0.012, 4,
                        st["rim"], caps=False)
        prims.cylinder(mb, P((pivot[0] - 40.0, pivot[1], pivot[2])), P((pivot[0] + 16.0, pivot[1], pivot[2])), 0.036, 6, st["black"],
                       caps=(False, True))
        for z in range(2010, 2650, 80):   # the louvres
            x0, x1 = interp(rear, z) + 16.0, 1264.0
            yy = B.cab_y(0.5 * (x0 + x1), z)
            lo, hi = sorted((side * (yy - 24.0), side * (yy + 4.0)))
            kit.box(mb, (x0, lo, z - 17.0), (x1, hi, z + 17.0), st["rim"])
        yy = B.cab_y(2080.0, 1345.0)   # the door handle's bar, inside its pocket
        lo, hi = sorted((side * (yy - 36.0), side * (yy - 8.0)))
        kit.box(mb, (1984.0, lo, 1332.0), (2176.0, hi, 1358.0), st["rim"])
        # a small work lamp on the front pillar, and the dark sill under the door
        yy = B.cab_y(2430.0, 1960.0)
        lo, hi = sorted((side * (yy - 10.0), side * (yy + 88.0)))
        kit.box(mb, (2400.0, lo, 1915.0), (2476.0, hi, 2005.0), st["black"])
        lo, hi = sorted((side * (yy + 4.0), side * (yy + 74.0)))
        kit.box(mb, (2476.0, lo, 1929.0), (2481.0, hi, 1991.0), st["lens"], skip=("-0",))
        yy = B.cab_y(1700.0, 1010.0)
        lo, hi = sorted((side * (yy - 150.0), side * (yy - 26.0)))
        kit.box(mb, (1010.0, lo, 905.0), (2360.0, hi, 1003.0), st["rim"], skip=("+2",))
    z = interp(B.roof, 1480.0) - 12.0
    prims.cylinder(mb, P((1480.0, 610.0, z)), P((1480.0, 610.0, z + 62.0)), 0.092, 8, st["white"], caps=(False, True), r1=0.060)
    # the rear window's wiper
    prims.tube_path(mb, [P((B.ear(2335.0) - 26.0, 60.0, 2335.0)), P((B.ear(2470.0) - 14.0, -260.0, 2470.0)), P((B.ear(2560.0) - 12.0, -470.0, 2560.0))],
                    0.014, 4, st["black"])


def mast(mb, spec, st, lod):
    """The rear work-lamp mast on the deck's right rail: two legs meeting at a kink, a pole on to the lamp head (2,927 mm)."""
    leg, strut = [[tuple(p) for p in q] for q in spec["mast"]["side"]]
    y = spec["deck"]["y"] - 28.0
    foot, kink, top = leg[0], max(leg, key=lambda p: p[0]), leg[kit.near(leg, (-1600, 2899))]
    sides = 5 if lod == 0 else 3
    prims.tube_path(mb, [P((foot[0], y, foot[1])), P((kink[0], y, kink[1])), P((top[0], y, top[1]))], 0.032, sides + 1, st["black"])
    s0 = (0.5 * (strut[0][0] + strut[3][0]), 0.5 * (strut[0][1] + strut[3][1]))
    prims.tube_path(mb, [P((s0[0], y, s0[1])), P((kink[0] + 8.0, y, kink[1] + 60.0))], 0.025, sides, st["black"], caps=False)
    hx = [p[0] for p in leg if p[1] > 2850]
    kit.box(mb, (min(hx), y - 80.0, 2852.0), (max(hx) + 30.0, y + 80.0, spec["mast"]["top"]), st["black"])
    if lod == 0:
        prims.cylinder(mb, P((min(hx), y, 2890.0)), P((min(hx) - 10.0, y, 2890.0)), 0.034, 8, st["lens"], caps=(False, True))


# ---------------------------------------------------------------------------------------------------------------
def lod_far(mb, spec, B, st, lod):
    """LOD2: the shells coloured face by face, each track one closed band, no wheels."""
    r = spec["running"]
    y0, y1 = r["track_y"]
    if True:
        shells(mb, spec, B, st, lod)
        loop = rdp_closed(r["belt"], 45.0)
        grow = offset_in(loop, -70.0)   # out to the grousers' tips
        for side in (1, -1):
            prims.prism(mb, [(x * MM, z * MM) for x, z in grow], (0.0, side * y0 * MM, 0.0), U, W, (0.0, float(side), 0.0), (y1 - y0) * MM,
                        st["alu"], side_style=st["alu"])
        hull(mb, spec, st)
        deck(mb, spec, st, lod)
        fenders(mb, spec, st, lod)


def box_mm(mb, lo, hi, style, skip=()):
    prims.box(mb, P(lo), P(hi), style, skip=skip)


def build(spec, lod, stage):
    st = styles(lod)
    B = Body(spec["body"])
    a = Asset("skogkatt_800")
    mb = MeshBuilder()
    parts, pivots = {}, {}
    if lod >= 2:
        if lod == 2:
            lod_far(mb, spec, B, st, lod)
        else:
            lod3(mb, spec, st)
        shell_tris = 0
    else:
        shells(mb, spec, B, st, lod)
        shell_tris = mb.tri_count()
        running(mb, parts, pivots, spec, st, lod)
        hull(mb, spec, st)
        deck(mb, spec, st, lod)
        fenders(mb, spec, st, lod)
        roof_fittings(mb, spec, B, st, lod)
        if lod == 0:
            cage(mb, spec, st)
            exhaust(mb, spec, B, st)
            cab_fittings(mb, spec, B, st)
            scoop_vanes(mb, spec, B, st)
        mast(mb, spec, st, lod)
    body_tris = mb.tri_count() + sum(p.tri_count() for p in parts.values())
    if lod < 3:   # the attachments: their moving parts, and what they pin to on the hull
        before = mb.tri_count()
        blade.build(mb, parts, spec, st, lod)
        blade_tris = sum(p.tri_count() for k, p in parts.items() if k.startswith(("blade_", "wing_"))) + mb.tri_count() - before
        before = mb.tri_count()
        tiller.build(mb, parts, spec, st, lod)
        tiller_tris = sum(p.tri_count() for k, p in parts.items() if k.startswith("tiller_")) + mb.tri_count() - before
    else:   # LOD3 draws them as two of its boxes
        blade_tris = tiller_tris = 10
        body_tris -= 20
    sockets, socket_parents = {}, {}
    for mod in (blade, tiller):
        pv, so, sp = mod.pivots(spec)
        pivots.update(pv)
        sockets.update(so)
        socket_parents.update(sp)
    a.body = mb
    a.parts, a.pivots = parts, pivots
    piv = {p["name"]: p for p in spec["pivots"]}
    ring = piv["winch_turret"]["at"]
    a.sockets = {"winch": P((ring[0], ring[1], ring[2] + WINCH_RAISE)), **sockets}   # the winch asset's turret ring, and what the rams aim at
    a.socket_parents = socket_parents
    r = spec["running"]
    a.dims.update({"trackWidth": r["track_y"][1] - r["track_y"][0], "overTracks": 2 * r["track_y"][1], "wheelsPerSide": 7,
                   "grousersPerTrack": r["grousers"]["per_track"], "roofZ": max(z for _, z in B.roof),
                   "bladeOpen": spec["blade"]["open"], "bladeFolded": spec["blade"]["folded"], "bladeHeight": spec["blade"]["height"],
                   "wingFoldDeg": spec["blade"]["fold_deg"], "tillerComb": 2 * spec["tiller"]["comb_half"],
                   # what the game rolls the tracks and turns the wheels by: the bars' mean pitch round the belt, the
                   # tyres' radius (road wheels and idler), the sprocket's teeth (one bar a tooth)
                   "grouserPitch": round(belt_length(r["belt"]) / r["grousers"]["per_track"], 2),
                   "wheelRadius": r["road_wheel"]["tyre_r"], "sprocketTeeth": r["sprocket"]["teeth"]})
    # the blade stays upright as it lifts: blade_level against blade_lift (degrees), and the lift ram's length (mm)
    a.tables = {"bladeLift": [row["lift"] for row in spec["blade"]["linkage"]],
                "bladeLevel": [row["blade_level"] for row in spec["blade"]["linkage"]],
                "bladeRam": [row["ram"] for row in spec["blade"]["linkage"]]}
    counts = {"body": mb.tri_count(), **{k: p.tri_count() for k, p in parts.items()}}
    a.part_tris = {k: v for k, v in counts.items() if v}
    total = sum(counts.values())
    groups = {"body": body_tris, "blade": blade_tris, "tiller": tiller_tris}
    print(f"skogkatt_800 LOD{lod}: " + ", ".join(f"{k} {v} of {SHARES[k][lod]}" for k, v in groups.items())
          + (f" (shells {shell_tris})" if lod < 2 else "") + f"; total {total} (target {TARGETS[lod]})", flush=True)
    for k, v in groups.items():
        if v > SHARES[k][lod]:
            raise SystemExit(f"skogkatt_800 LOD{lod}: the {k} has {v} triangles, over its share {SHARES[k][lod]}")
    if total > TARGETS[lod]:
        raise SystemExit(f"skogkatt_800 LOD{lod}: {total} triangles, over the groomer's share {TARGETS[lod]}")
    return a


def belt_length(belt):
    return sum(math.hypot(belt[(i + 1) % len(belt)][0] - belt[i][0], belt[(i + 1) % len(belt)][1] - belt[i][1]) for i in range(len(belt)))


def lod3(mb, spec, st):
    r = spec["running"]
    y0, y1 = r["track_y"]
    xs = [p[0] for p in r["belt"]]
    for side in (1, -1):
        box_mm(mb, (min(xs), min(side * y0, side * y1), 0.0), (max(xs), max(side * y0, side * y1), 900.0), st["alu"], skip=("-2",))
    box_mm(mb, (-2338.0, -965.0, 900.0), (-150.0, 965.0, 1420.0), st["deck"], skip=("-2",))
    box_mm(mb, (-127.0, -1300.0, 900.0), (800.0, 1300.0, 2100.0), st["red"], skip=("-2", "+0"))
    box_mm(mb, (800.0, -1250.0, 900.0), (2600.0, 1250.0, 1550.0), st["red"], skip=("-2", "+2"))
    box_mm(mb, (900.0, -1200.0, 1550.0), (2500.0, 1200.0, 2750.0), st["glass"], skip=("-2",))
    box_mm(mb, (3870.0, -2975.0, 60.0), (4220.0, 2975.0, 1100.0), st["blade"], skip=("-2",))    # the blade, down
    box_mm(mb, (-4540.0, -2750.0, 0.0), (-3380.0, 2750.0, 640.0), st["mat"], skip=("-2",))    # the tiller, down
