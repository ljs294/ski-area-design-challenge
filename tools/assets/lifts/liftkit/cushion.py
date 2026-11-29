"""Rounded seat cushions (base art style T3, owner 2026-11-28: "rounder chunkier cushions", more triangles allowed on the
whole chair). A cushion is a box with every edge rounded (a box grown by a ball): its section across the seat is a
rounded rectangle, and toward each end the section shrinks on a quarter circle to a flat end face, so the cushion reads
as a pillow from every side. A chair spec turns cushions on with a "cushions" block (chair.cushion_spec); without one
the chairs build as before."""
import math

from mathutils import Vector

from . import prims


def rounded_rect(hu, hw, r, steps):
    """The (u, w) points of a rectangle with half sizes hu, hw and corners rounded by r, counter-clockwise from the
    front-bottom corner's arc; steps segments per corner (steps = 0: the plain rectangle)."""
    r = min(r, hu, hw)
    pts = []
    for cu, cw, a0 in ((1, -1, -math.pi / 2), (1, 1, 0.0), (-1, 1, math.pi / 2), (-1, -1, math.pi)):
        ou, ow = cu * (hu - r), cw * (hw - r)
        for k in range(steps + 1):
            a = a0 + (math.pi / 2) * (k / steps if steps else 0.5)
            pts.append((ou + r * math.cos(a), ow + r * math.sin(a)))
    return pts


def cushion(mb, centre, axes, half, radius, corner_steps, end_steps, style, crown=0.0):
    """A pillow centred on `centre` (m): axes = (depth, width, up) unit vectors, half = their half sizes (m), every edge
    rounded by `radius` (m) in corner_steps segments across and end_steps toward each end (0: square ends, still
    rounded across). crown: the top bulges up this much (m) in the middle of the width, the soft look of a filled pad.
    The sides shade smooth; the two end faces are flat fans."""
    c = Vector(centre)
    ea, ev, ew = (Vector(x).normalized() for x in axes)
    hu, hv, hw = half
    r = min(radius, hu, hv, hw) * 0.999
    if end_steps:
        phis = [(math.pi / 2) * (j / end_steps) for j in range(1, end_steps + 1)]
        ends = [(r * math.sin(p), (hv - r) + r * math.cos(p)) for p in phis]   # (corner radius, distance from centre)
    else:
        ends = [(r, hv)]
    stations = [(s, -d) for s, d in ends] + [(s, d) for s, d in reversed(ends)]

    def ring(s, d):
        bulge = crown * max(0.0, 1.0 - (d / hv) ** 2)
        pts = rounded_rect(hu - r + s, hw - r + s, s, corner_steps)
        top = hw - r + s
        return [tuple(c + ea * u + ev * d + ew * (w + (bulge * (w + top) / (2 * top) if top > 0 else 0.0)))
                for u, w in pts]

    rings = [ring(s, d) for s, d in stations]
    idx = [mb.verts_lift(q) for q in rings]
    side = style.but(smooth=True)
    n = len(rings[0])
    for i in range(len(idx) - 1):
        a, b = idx[i], idx[i + 1]
        for k in range(n):
            k1 = (k + 1) % n
            mid = sum((Vector(rings[i][k]), Vector(rings[i][k1]), Vector(rings[i + 1][k1]), Vector(rings[i + 1][k])), Vector()) / 4
            mb.face([a[k], a[k1], b[k1], b[k]], side, tuple(mid - (c + ev * ev.dot(mid - c))))
    flat = style.but(smooth=False)
    for q, out in ((rings[0], -ev), (rings[-1], ev)):
        prims.fan(mb, q, sum((Vector(p) for p in q), Vector()) / len(q), flat, out)


def seat_and_back(mb, cs, seats, v0, v1, seat_top, back_rear, near, style, steel):
    """A chair's seat and back cushions (m; chair frame u, v, w). seat_top: the seat's top line, back to front, (u, w)
    pairs; the seat cushions hang under it (a crown on top) on a thin steel pan. back_rear: the backrest's rear face,
    bottom to top; the back cushions grow forward from it. cs (mm): {"seat"/"back": {thick, radius, crown; the back's "rise" past the board's top}, "gap"
    between riders, "pan" thickness, "steps": [corner, end] up close, "far": [corner, end] at LOD1, "perSeat": false
    for one pad across the bench up close too}. Up close one cushion per rider unless perSeat is false; far out one
    across the bench."""
    def m(x):
        return x / 1000.0

    cstep, estep = cs["steps"] if near else cs["far"]
    width = v1 - v0
    if near and cs.get("perSeat", True):
        gap = m(cs["gap"])
        spans = [(v0 + width * k / seats + gap / 2, v0 + width * (k + 1) / seats - gap / 2) for k in range(seats)]
    else:   # one pad across the bench (the owner, 2026-11-28: "one single pad for the entire chair")
        spans = [(v0, v1)]
    V = Vector((0.0, 1.0, 0.0))

    def line(p, q):
        p, q = Vector((p[0], 0.0, p[1])), Vector((q[0], 0.0, q[1]))
        return (p + q) / 2, (q - p).length, (q - p).normalized()

    # the seat: depth along its top line, up square to it
    mid, length, along = line(*seat_top)
    up = Vector((-along.z, 0.0, along.x))
    if up.z < 0:
        up = -up
    s = cs["seat"]
    t = m(s["thick"])
    for a, b in spans:
        c = mid - up * (t / 2) + V * ((a + b) / 2)
        cushion(mb, c, (along, V, up), (length / 2, (b - a) / 2, t / 2), m(s["radius"]), cstep, estep, style, m(s.get("crown", 0)))
    pan = m(cs["pan"])
    prims.obox(mb, mid - up * (t + pan / 2) + V * ((v0 + v1) / 2), (along, V, up), (length / 2 * 0.92, width / 2, pan / 2), steel,
               skip=("-1", "+1"))
    # the back: along its lean, forward square to it
    mid, length, lean = line(*back_rear)
    fwd = Vector((lean.z, 0.0, -lean.x))
    if fwd.x < 0:
        fwd = -fwd
    b_ = cs["back"]
    rise = m(b_.get("rise", 0))   # the back pad runs this much past the board's top, up its lean (a taller back)
    mid, length = mid + lean * (rise / 2), length + rise
    t = m(b_["thick"])
    for a, b in spans:
        c = mid + fwd * (t / 2) + V * ((a + b) / 2)
        cushion(mb, c, (lean, V, fwd), (length / 2, (b - a) / 2, t / 2), m(b_["radius"]), cstep, estep, style, m(b_.get("crown", 0)))


def tris(corner_steps, end_steps):
    """Triangles in one cushion."""
    n = 4 * (corner_steps + 1)
    rings = 2 * max(1, end_steps)
    return 2 * n * (rings - 1) + 2 * n
