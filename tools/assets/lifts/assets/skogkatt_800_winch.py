"""Skogkatt 800 W groomer: the winch (task 4.33, build 4; Gate 2b). Its own asset, on skogkatt_800's "winch" socket.

The winch machine is the 800 with this on its deck; the plain 800 is the same machine without it. The asset's origin
is the turret's ring (the socket): x forward, y to the machine's right, z up, as the machine's frame.
  winch_turret   the red housing on its ring, turning all the way round: the side view's outline across the plan's
                 width with softened shoulders, its underside lifted outside the ring to clear the engine cover at
                 every turn (swing_floor; the ring itself stands cat.WINCH_RAISE above the drawn one), the round drum guard domed on the right and flat on the left, two work
                 lamps on its rear, the boom's root lugs and its rest.
  winch_boom     the boom pitching on the root pin (0 to 20 degrees up): the side view's outline with its three
                 cut-outs right through, 152 mm wide, narrowing to the tip (the plan); the name cut into both sides.
  winch_sheave   the rope's wheel at the tip (a spinning part).
The ring's foot stays with the deck (the body). Nothing hangs from the tip: no hook (the task's guardrail).
"""
import math

from mathutils import Vector, geometry

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import MeshBuilder

import skogkatt_800 as cat
import skogkatt_kit as kit
from skogkatt_kit import MM, U, V, W, P, inside, part, rdp_closed

KIND = "groomer"
LODS = 4
SPEC = "skogkatt_800.json"
TARGETS = (3000, 500, 140, 24)   # the winch's share of the groomer (32,000 / 6,000 / 900 / 100)
NAME = "SKOGKATT"
CLEAR = 20.0   # mm between the turning housing and the engine cover under it


def swing_floor(spec):
    """The lowest the turret may reach at a distance r from its axis (mm, the winch's frame): the engine cover's top line
    there plus CLEAR. The cover rises toward the cab and is highest on the centre line, so that line is the highest
    thing at that distance all the way round. Its steep rear wall counts as a step of its full height, a little early,
    so an underside drawn through a few stations stays over it."""
    B = cat.Body(spec["body"])
    ax, az = spec["winch"]["axis"]
    x0, x1 = B.rear_hi[0][0], B.cover_top[0][0]   # the rear wall's foot (nothing stands above the deck behind it) and its top
    return lambda r: -1e9 if ax + r < x0 - 20.0 else B.cover_hi(max(ax + r, x1)) - (az + cat.WINCH_RAISE) + CLEAR


def with_low_points(out, below=320.0, step=80.0):
    """A closed outline with points added along its low edges, so the underside can bend to the swing's floor."""
    pts = []
    for a, b in zip(out, out[1:] + out[:1]):
        n = max(1, math.ceil(math.hypot(b[0] - a[0], b[1] - a[1]) / step)) if min(a[1], b[1]) < below else 1
        pts += [(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n)]
    return pts


def boom_half(x, ax):
    """The boom's half width at a machine x: 76 mm, narrowing over its last 600 mm to 38 at the tip (the plan)."""
    xm = x + ax
    return 76.0 - 38.0 * min(1.0, max(0.0, (xm - 2988.0) / 604.0))


def housing(t, w, rel, st, lod, floor):
    out = rdp_closed([rel(p) for p in w["side"]["housing"]], {0: 12.0, 1: 30.0}.get(lod, 70.0))
    if lod == 0:
        out = with_low_points(out)
    cx, cz = sum(p[0] for p in out) / len(out), sum(p[1] for p in out) / len(out)
    y0, y1 = w["housing_y"][0], 520.0
    shrink = lambda k: [(cx + (x - cx) * k, cz + (z - cz) * k) for x, z in out]
    if lod >= 2:
        kit.sweep(t, [[(x, y, z) for x, z in out] for y in (y0, y1)], st["red"])
        return
    if lod == 0:   # rounded shoulders, as photographed; stations between them for the underside
        n = math.ceil((y1 - y0 - 250.0) / 110.0)
        mid = [(y0 + 125.0 + (y1 - y0 - 250.0) * i / n, out) for i in range(n + 1)]
        rings = [(y0, shrink(0.80)), (y0 + 42.0, shrink(0.93))] + mid + [(y1 - 42.0, shrink(0.93)), (y1, shrink(0.80))]
    else:
        rings = [(y0, shrink(0.88)), (y0 + 90.0, out), (0.0, out), (y1 - 90.0, out), (y1, shrink(0.88))]
    # the underside outside the ring: lifted to the swing's floor, so the housing turns clear of the cover
    kit.sweep(t, [[(x, y, max(z, floor(math.hypot(x, y)))) for x, z in sec] for y, sec in rings], st["red"])
    d = w["drum"]
    c = rel(d["at"])
    seg = 16 if lod == 0 else 8
    # the drum's guard: a domed cover on each side (photographs)
    prof = [(d["r"], -40.0), (d["r"], 40.0), (d["r"] - 40.0, 92.0), (0.62 * d["r"], 122.0), (d["hub_r"], 130.0)]
    if lod > 0:
        prof = [(d["r"], -40.0), (d["r"], 40.0), (0.62 * d["r"], 122.0), (d["hub_r"], 130.0)]
    for yc, axis in ((y1 - 30.0, V), (y0 + 30.0, (0.0, -1.0, 0.0))):
        for r, h in prof:   # the round guards cannot bend to the floor: the ring's height (cat.WINCH_RAISE) must carry them over
            y = yc + axis[1] * h
            low = min(c[1] - r * math.cos(a) - floor(math.hypot(c[0] + r * math.sin(a), y)) for a in (math.radians(k) for k in range(-90, 91)))
            if abs(y) > y1 - 80.0 and low < -0.5 * CLEAR:
                raise SystemExit(f"skogkatt_800_winch: a drum guard turns {-low - CLEAR:.0f} mm into the engine cover; raise cat.WINCH_RAISE")
        prims.lathe(t, P((c[0], yc, c[1])), axis, [(r * MM, h * MM) for r, h in prof], seg, st["red"], closed=False, side=1)
        o = axis[1]
        prims.cylinder(t, P((c[0], yc + o * 126.0, c[1])), P((c[0], yc + o * 134.0, c[1])), d["hub_r"] * MM, seg, st["red"], caps=(False, True))
    # the rear mouth: the rope drum's grey guard and two lamps in a dark opening between red cheeks, under a red lip
    rear = [rel(p) for p in w["side"]["rear"][0]]
    poly = rear + [(rear[-1][0] + 40.0, rear[-1][1] + 120.0), (rear[0][0] + 60.0, rear[0][1] - 60.0)]
    kit.slab_side(t, [(x + 52.0, z) for x, z in poly], -250.0, 250.0, st["black"])
    top, low = rear[0], rear[-1]
    if lod == 0:
        for ya, yb in ((-306.0, -250.0), (250.0, 306.0)):
            kit.slab_side(t, poly, ya, yb, st["red_rim"])
        kit.box(t, (top[0] - 30.0, -306.0, top[1] - 70.0), (top[0] + 90.0, 306.0, top[1] + 26.0), st["red_rim"])
        kit.box(t, (low[0] - 60.0, -306.0, low[1] - 10.0), (low[0] + 50.0, 306.0, low[1] + 70.0), st["red_rim"])
    lamp = rel((-1000.0, 2330.0))
    gx, gz = rear[1][0] + 52.0 + 170.0, 0.5 * (rear[0][1] + rear[1][1]) - 10.0
    kit.rod(t, (gx, -236.0, gz), (gx, 236.0, gz), 215.0, 12 if lod == 0 else 8, st["perf"], caps=(False, False))
    for s_ in (1, -1):
        at = (rear[2][0] + 46.0, s_ * 150.0, rear[3][1] + 20.0)
        if lod == 0:
            cat.lamp(t, P(at), (-1.0, 0.0, 0.0), 0.066, st, deep=0.040)
        else:
            prims.cylinder(t, P(at), P((at[0] - 40.0, at[1], at[2])), 0.060, 6, st["lens"], caps=(False, True))
    if lod == 0:   # the boom's rest and its root plates, in the housing's red
        rest = [rel(p) for p in w["side"]["rest"]]
        kit.slab_side(t, rest, -70.0, 70.0, st["red_rim"])
        root = [rel(p) for p in w["side"]["root"]]
        rc = (sum(p[0] for p in root) / len(root), sum(p[1] for p in root) / len(root))
        big = [(rc[0] + (x - rc[0]) * 1.9, rc[1] - 30.0 + (z - rc[1]) * 1.7) for x, z in root]
        for y in (-118.0, 86.0):
            kit.slab_side(t, big, y, y + 32.0, st["red_rim"])


def boom_faces(w, rel, ax, lod):
    """The boom's two sides as triangles (the outline less its cut-outs) and its rim strips: ([{pts, key, n, paint}], rims)."""
    tol = {0: 9.0, 1: 22.0}.get(lod, 60.0)
    out = rdp_closed([rel(p) for p in w["side"]["boom"]], tol)
    holes = [rdp_closed([rel(p) for p in h], tol) for h in w["side"]["cutouts"][:3 if lod == 0 else 2 if lod == 1 else 0]]
    verts, polys = [], []
    for loop in [out] + holes:
        polys.append(list(range(len(verts), len(verts) + len(loop))))
        verts += loop
    vo, _, fo, _, _, _ = geometry.delaunay_2d_cdt([Vector(v) for v in verts], [], polys, 0, 1e-3, True)
    tris = []
    for f in fo:
        q = [(vo[i][0], vo[i][1]) for i in f]
        c = (sum(p[0] for p in q) / len(q), sum(p[1] for p in q) / len(q))
        if abs(kit.area2(q)) > 2.0 and inside(c, out) and not any(inside(c, h) for h in holes):
            tris.append(q)
    return out, holes, tris


def boom(b, w, rel, ax, st, lod):
    out, holes, tris = boom_faces(w, rel, ax, lod)
    hw = lambda x: boom_half(x, ax)
    for side in (1, -1):
        faces = [{"pts": [(x, side * hw(x), z) for x, z in q], "key": "red", "n": (0.0, float(side), 0.0), "paint": True} for q in tris]
        if lod == 0:   # the name on the web ahead of the long cut-out, read from outside on either side
            a, c = rel((1990.0, 3048.0)), rel((2700.0, 2992.0))
            if side > 0:
                proj, a2, c2 = kit.side_xz, a, c
            else:
                proj, a2, c2 = (lambda q: (-q[0], q[2])), (-c[0], c[1]), (-a[0], a[1])
            regs = [kit.region(k, poly) for k, poly in kit.lettering(NAME, a2, c2, 100.0, "white", "red")]
            kit.emit(b, kit.paint(faces, regs, proj=proj), st)
        else:
            kit.emit(b, kit.paint(faces, [], cuts=False), st)
    for loop, sign in [(out, 1.0)] + [(h, -1.0) for h in holes]:
        wind = (1.0 if kit.area2(loop) > 0 else -1.0) * sign
        for (x0, z0), (x1, z1) in zip(loop, loop[1:] + loop[:1]):
            n = ((z1 - z0) * wind, 0.0, -(x1 - x0) * wind)
            q = [(x0, -hw(x0), z0), (x1, -hw(x1), z1), (x1, hw(x1), z1), (x0, hw(x0), z0)]
            b.face(b.verts_lift([P(p) for p in q]), st["red_rim"], n)


def sheave(s, w, rel, st, lod):
    c = rel(w["sheave"]["at"])
    r = w["sheave"]["r"]
    if lod == 0:
        prof = [(60.0, -28.0), (r, -28.0), (r - 26.0, 0.0), (r, 28.0), (60.0, 28.0)]   # a bright grooved wheel on a dark hub
        prims.lathe(s, P((c[0], 0.0, c[1])), V, [(a * MM, h * MM) for a, h in prof], 14, st["silver"], closed=True)
        kit.rod(s, (c[0], -46.0, c[1]), (c[0], 46.0, c[1]), 62.0, 8, st["steel"])
    else:
        kit.rod(s, (c[0], -28.0, c[1]), (c[0], 28.0, c[1]), r, 8, st["steel"])


def build(spec, lod, stage):
    st = cat.styles(lod)
    st["red_rim"] = st["red"].but(group=None)
    w = spec["winch"]
    ax, az = w["axis"]
    rel = lambda p: (p[0] - ax, p[1] - az)
    a = Asset("skogkatt_800_winch")
    mb = MeshBuilder()
    parts = {}
    root, tip = rel(w["boom_root"]), rel(w["sheave"]["at"])
    if lod < 3:
        housing(part(parts, "winch_turret"), w, rel, st, lod, swing_floor(spec))
        boom(part(parts, "winch_boom"), w, rel, ax, st, lod)
        if lod < 2:
            sheave(part(parts, "winch_sheave"), w, rel, st, lod)
            prims.cylinder(mb, P((0.0, 0.0, -25.0 - cat.WINCH_RAISE)), P((0.0, 0.0, 62.0)), 0.400, 16 if lod == 0 else 8, st["steel"], caps=(False, True))   # the ring's foot
    else:
        hx = [rel(p)[0] for p in w["side"]["housing"]]
        hz = [rel(p)[1] for p in w["side"]["housing"]]
        kit.box(part(parts, "winch_turret"), (min(hx), w["housing_y"][0], min(hz)), (max(hx), 520.0, max(hz)), st["red"], skip=("-2",))
        kit.box(part(parts, "winch_boom"), (root[0], -76.0, tip[1]), (tip[0], 76.0, rel((0.0, w["boom_top"]))[1]), st["red"], skip=("-0",))
    a.body, a.parts = mb, parts
    a.pivots = {
        "winch_turret": {"pos": (0.0, 0.0, 0.0), "axis": W, "limits": [-180.0, 180.0], "hinge": True},
        "winch_boom": {"pos": P((root[0], 0.0, root[1])), "axis": (0.0, -1.0, 0.0), "parent": "winch_turret", "limits": [0.0, 20.0], "hinge": True},
        "winch_sheave": {"pos": P((tip[0], 0.0, tip[1])), "axis": V, "parent": "winch_boom", "spin": True},
    }
    a.sockets = {"rope": P((tip[0], 0.0, tip[1]))}   # where the rope leaves the boom: the sheave's axle
    a.socket_parents = {"rope": "winch_boom"}
    a.dims.update({"boomWidth": w["boom_width"], "boomReach": tip[0], "boomTop": w["boom_top"] - az, "drumGuard": 2 * w["drum"]["r"]})
    counts = {"body": mb.tri_count(), **{k: p.tri_count() for k, p in parts.items()}}
    a.part_tris = {k: v for k, v in counts.items() if v}
    total = sum(counts.values())
    print(f"skogkatt_800_winch LOD{lod}: " + ", ".join(f"{k} {v}" for k, v in counts.items() if v) + f"; total {total} (target {TARGETS[lod]})", flush=True)
    if total > TARGETS[lod]:
        raise SystemExit(f"skogkatt_800_winch LOD{lod}: {total} triangles, over the winch's share {TARGETS[lod]}")
    return a
