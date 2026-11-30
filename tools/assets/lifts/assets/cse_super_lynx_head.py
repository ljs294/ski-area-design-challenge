"""CSE Super Lynx fan gun: the barrel head (task 4.33, build 1 of 3; the carriage and the tower follow).

The head, from photos of a manual fan gun: a gloss-black barrel (a linear taper from the mouth, a lap seam, a
constant middle carrying the livery band, then a bell to a thin lip), the nozzle ring of 30 short nozzles just
ahead of the mouth, the domed guard on the intake (rim, two cross bars and a bold 10 x 10 wire grid), the motor with
its dome inside, the dark 7-blade propeller (a spinning part) and the fittings: plug, cable, ring tees, feed hoses
into the curved valve bank on the skin, blue hoses, the seated water valve with gauge and handle, rear water hose with
its coupling, pivot blocks, tilt lug and the lifting lug.

Dimensions: cse_super_lynx.json, generated from the drawings (Gate 1 Rev D + Gate 2 round 2 = Rev E; mm; u back from
the datum,
lat + the gun's right, vert + up; clock angles seen from the rear, 0 at the top, + toward the gun's right). The
asset's frame: origin on the barrel's axis at the pivot (u = pivot.u), U toward the nozzle (the way it fires),
V the gun's right, W up. Tycoon (T3): hoses and cable 1.3x thick, saturated blue, a polished coupling.
"""
import math

from mathutils import Vector

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import MeshBuilder, Style

KIND = "fangun"
LODS = 4
SPEC = "cse_super_lynx.json"
TARGETS = (4200, 840, 80, 8)    # the head's share of the whole gun's 6,000 / 1,200 / 120 / 16; the build fails past it


def styles(lod):
    return {
        "barrel": Style("gloss_black", snow=0.4),
        "band": Style("livery", livery=1.0, snow=0.4),
        "black": Style("paint_dark", snow=0.3),     # blocks, lugs
        "hose": Style("rubber", snow=0.2),
        "chrome": Style("machined", snow=0.2),
        "steel": Style("galvanised", snow=0.3),
        "alu": Style("aluminium", snow=0.3),
        "white": Style("white", snow=0.2),
        "blue": Style("spring_blue", snow=0.2),
        "grey": Style("paint_grey", snow=0.3),
        "dark": Style("trim_dark", snow=0.2),
        "red": Style("sheave_red", snow=0.2),
        "brass": Style("safety_yellow", snow=0.2),
        "motor": Style("paint_grey"),
        "prop": Style("paint_dark"),   # blades and hub read dark inside the mouth (photos o03, o04)
    }


# the drawings' colours to styles; black tubes are hoses (rubber), black boxes painted steel
COLOUR = {"chrome": "chrome", "steel": "steel", "white": "white", "alu": "alu", "blue": "blue", "grey": "grey",
          "dark": "dark", "red": "red", "copper": "brass", "brass": "brass", "black": "black"}
HOSE = ("black", "blue")
POLISHED = ("cam coupling",)   # tycoon: the coupling in bright metal


class Head:
    """The drawings' frame (mm: u back from the ring, lat right, vert up) to the asset's (m: U forward, V right, W up),
    origin at the pivot. U = (pivot.u - u): u runs back, U forward, so the map flips one axis (det -1); lat and vert keep
    their senses, so the gun's right stays its right."""

    def __init__(self, spec):
        self.u0 = spec["pivot"]["u"]

    def p(self, u, lat=0.0, vert=0.0):
        return Vector(((self.u0 - u) / 1000.0, lat / 1000.0, vert / 1000.0))

    def d(self, du, dlat=0.0, dvert=0.0):   # a direction
        return Vector((-du, dlat, dvert))


BACK = Vector((-1.0, 0.0, 0.0))   # u increasing: toward the intake


def radial(a_deg):
    a = math.radians(a_deg)
    return Vector((0.0, math.sin(a), math.cos(a)))


def tangential(a_deg):
    a = math.radians(a_deg)
    return Vector((0.0, math.cos(a), -math.sin(a)))


def chaikin(pts, it=1):
    p = [Vector(q) for q in pts]
    for _ in range(it):
        if len(p) < 3:
            break
        q = [p[0]]
        for a, b in zip(p[:-1], p[1:]):
            q += [a * 0.75 + b * 0.25, a * 0.25 + b * 0.75]
        q.append(p[-1])
        p = q
    return p


def resample(pts, nseg):
    """nseg + 1 points evenly along a polyline, its ends kept."""
    p = [Vector(q) for q in pts]
    cum = [0.0]
    for a, b in zip(p[:-1], p[1:]):
        cum.append(cum[-1] + (b - a).length)
    out, j = [], 0
    for k in range(nseg + 1):
        s = cum[-1] * k / nseg
        while j < len(p) - 2 and cum[j + 1] < s:
            j += 1
        seg = cum[j + 1] - cum[j]
        t = 0.0 if seg <= 0 else (s - cum[j]) / seg
        out.append(p[j].lerp(p[j + 1], min(max(t, 0.0), 1.0)))
    return out


def route(pts, smooth, lod):
    """A tube's centre line for a LOD: up close a curve (Chaikin) resampled to about 100 mm a segment, never fewer
    segments than the drawing's; at LOD1 the drawing's points thinned to about 250 mm a segment."""
    L = sum((b - a).length for a, b in zip(pts[:-1], pts[1:])) * 1000
    raw = len(pts)
    if lod == 0:
        if not smooth or raw < 3:
            return pts
        return resample(chaikin(pts, 2), max(raw - 1, round(L / 100)))
    return resample(pts, max(1, min(raw - 1, round(L / 250))))


def outer_radius(spec, u):
    """The barrel's outside radius (mm) at u, or None off the barrel (ahead of the mouth, behind the lip)."""
    tp, cy, fl = spec["taper"], spec["cylinder"], spec["flare"]
    if u < tp["u0"] or u > fl["u1"]:
        return None
    if u <= tp["u1"]:
        return (tp["d0"] + (tp["d1"] - tp["d0"]) * (u - tp["u0"]) / (tp["u1"] - tp["u0"])) / 2
    if u <= cy["u1"]:
        return cy["d"] / 2
    offs = fl["offsets"]
    for (ua, da), (ub, db) in zip(offs[:-1], offs[1:]):
        if u <= ub:
            return (da + (db - da) * (u - ua) / (ub - ua)) / 2
    return fl["d1"] / 2


def clear_of_barrel(pts, spec, H, d):
    """Pushes a tube's centre line out to lie on the barrel, not in it: the drawings route hoses at their real
    thickness, the game draws them thicker (tycoon), and a curve's chords cut inside a round barrel. A point deeper
    than the wall plus the tube's radius is inside the barrel on purpose and is left alone."""
    wall = spec["wall"]["t"]
    out = []
    for q in pts:
        u = H.u0 - q.x * 1000
        rb = outer_radius(spec, u)
        rad = math.hypot(q.y, q.z) * 1000
        need = None if rb is None else rb + d / 2 + 1.0
        if need is not None and rb - wall - d / 2 < rad < need:
            k = need / rad
            q = Vector((q.x, q.y * k, q.z * k))
        out.append(q)
    return out


def outer_profile(spec, lod):
    """The barrel's outside as (radius, u) mm, mouth to lip."""
    tp, sm, cy, fl = spec["taper"], spec["seam"], spec["cylinder"], spec["flare"]
    pts = [(tp["d0"] / 2, tp["u0"]), (tp["d1"] / 2, sm["u"])]
    if lod == 0:
        pts.append((cy["d"] / 2, sm["u"]))   # the lap: B stands proud of A (too small to read past 12 m)
    pts.append((cy["d"] / 2, cy["u1"]))
    offs = fl["offsets"][1:]
    assert len(offs) >= 3, "flare.offsets: the bell needs at least 4 stations"
    if lod == 1:   # the bell's middle station and the lip
        offs = [offs[len(offs) // 2], offs[-1]]
    pts += [(d / 2, u) for u, d in offs]
    return pts


def barrel(mb, spec, H, st, lod):
    tp, cy, fl, wall = spec["taper"], spec["cylinder"], spec["flare"], spec["wall"]["t"]
    seg = {0: 30, 1: 12, 2: 8}[lod]
    c = H.p(0.0)
    out = outer_profile(spec, lod)
    # the livery band on B (tycoon T3), 2 mm proud, its face only: at every level that draws the barrel (from 150 m
    # the player's colour is what tells their guns apart)
    b0, b1, rb = cy["u0"] + 60, cy["u1"] - 40, cy["d"] / 2 + 2
    prims.lathe(mb, c, BACK, [(rb / 1000, b0 / 1000), (rb / 1000, b1 / 1000)], seg, st["band"], closed=False)
    if lod == 2:   # the outside only (mouth, seam, end of B, lip), and a dark disc inside the mouth so it isn't see-through
        prims.lathe(mb, c, BACK, [(r / 1000, u / 1000) for r, u in [out[0], out[1], out[2], out[-1]]], seg, st["barrel"],
                    closed=False, side=-1)
        ud = tp["u0"] + 100
        rd = outer_radius(spec, ud) - wall
        disc = [H.p(ud) + radial(360.0 * k / seg + 180.0 / seg) * (rd / 1000) for k in range(seg)]
        mb.face(mb.verts_lift(disc), st["black"], tuple(-BACK))
        return
    # the inside: the wall's thickness in from the outside (fewer points; the bell's inside is seen only from behind)
    offs = fl["offsets"]
    assert len(offs) >= 5, "flare.offsets: the inside of the bell takes two middle stations"
    inner = [(fl["d1"] / 2 - wall, fl["u1"] - wall)]
    inner += [(offs[k][1] / 2 - wall, offs[k][0]) for k in ((len(offs) - 2, len(offs) // 2 - 1) if lod == 0 else ())]
    inner += [(cy["d"] / 2 - wall, cy["u1"]), (tp["d1"] / 2 - wall, tp["u1"]),   # A's inside meets B's at A's end
              (tp["d0"] / 2 - wall, tp["u0"])]
    prof = [(r / 1000, u / 1000) for r, u in out + inner]
    prims.lathe(mb, c, BACK, prof, seg, st["barrel"], closed=True)


def nozzle_ring(mb, spec, H, st, lod):
    rg, tp = spec["ring"], spec["taper"]
    R = rg["outer_d"] / 2 - rg["tube_d"] / 2
    n, sides = (30, 5) if lod == 0 else (12, 3)
    pts = [H.p(rg["u"]) + radial(360.0 * k / n) * (R / 1000) for k in range(n)]
    prims.tube_path(mb, pts, rg["tube_d"] / 2000, sides, st["chrome"], closed=True)
    if lod:
        return
    # the nozzles: short, on the ring's inner front face, aimed forward and in (photos o03, o04)
    tilt = math.radians(rg["nozzle_aim_deg"])
    fwd = Vector((1.0, 0.0, 0.0))
    for k in range(rg["nozzles"]):
        a = rg["nozzle_pitch_deg"] * k + rg["nozzle_pitch_deg"] / 2
        aim = fwd * math.cos(tilt) - radial(a) * math.sin(tilt)
        base = H.p(rg["u"]) + radial(a) * (R / 1000) + aim * (rg["tube_d"] / 2000 - 0.002)
        prims.cylinder(mb, base, base + aim * (rg["nozzle_len"] / 1000), rg["nozzle_d"] / 2000, 4, st["chrome"],
                       caps=(False, False))
    # six stand-offs back to the mouth
    for k in range(6):
        a = 30.0 + 60.0 * k
        prims.cylinder(mb, H.p(rg["u"]) + radial(a) * ((R - 10) / 1000),
                       H.p(tp["u0"] + 15) + radial(a) * ((tp["d0"] / 2 - 6) / 1000), 0.006, 4, st["steel"],
                       caps=(False, False))


def guard(mb, spec, H, st, lod):
    g = spec["guard"]
    Rr, u_rim, depth = g["rim_d"] / 2, g["u_rim"], g["dome_depth"]

    def dome(lat, vert):
        r2 = (lat * lat + vert * vert) / (Rr * Rr)
        return H.p(u_rim + depth * max(0.0, 1.0 - r2), lat, vert)

    if lod == 2:   # a flat octagon (the barrel's eight sides) facing back; the mouth's disc closes the front
        ring = [H.p(u_rim + depth * 0.5) + radial(45.0 * k + 22.5) * (Rr / 1000) for k in range(8)]
        mb.face(mb.verts_lift(ring), st["black"], tuple(BACK))
        return
    n, sides = (24, 4) if lod == 0 else (16, 3)
    prims.tube_path(mb, [H.p(u_rim) + radial(360.0 * k / n) * (Rr / 1000) for k in range(n)], g["rim_bar_d"] / 2000,
                    sides, st["steel"], closed=True)
    if lod == 0:   # the collar: lip to rim, so no daylight shows between the bell and the guard
        lip_r, lip_u = spec["lip"]["outer_d"] / 2, spec["lip"]["u"]
        prims.lathe(mb, H.p(0.0), BACK, [(lip_r / 1000, lip_u / 1000), (Rr / 1000, u_rim / 1000)], n, st["steel"],
                    closed=False)
    Rw = Rr * math.cos(math.pi / n) - g["rim_bar_d"] / 2   # inside the rim's chords: no wire end pokes past it
    wires = g["mesh_game_wires_each_way"] if lod == 0 else 2
    steps = 4 if lod == 0 else 1   # LOD1: straight wires, read from behind as the same grid
    for j in range(wires):
        v = -Rr + 2 * Rr * (j + 1) / (wires + 1)
        h = math.sqrt(max(Rw * Rw - v * v, 0.0))
        for across in (False, True):
            pts = []
            for k in range(steps + 1):
                s = -h + 2 * h * k / steps
                pts.append(dome(v, s) if not across else dome(s, v))
            prims.tube_path(mb, pts, 0.005, 3, st["steel"], caps=False)
    # the two cross bars, heavier, through the centre
    for across in (False, True):
        pts = [dome(0.0, s) if not across else dome(s, 0.0) for s in (-Rw, -Rw / 2, 0.0, Rw / 2, Rw)]
        prims.tube_path(mb, pts, 0.011, 4 if lod == 0 else 3, st["chrome"], caps=False)


def motor(mb, spec, H, st, lod):
    mo = spec["motor"]
    r, apex, ln = mo["body_d"] / 2, mo["dome_apex_u"], mo["body_len"]
    rd = mo["dome_d"] / 2
    u1 = apex - rd                 # the dome's base
    u0 = u1 - ln
    seg = 12 if lod == 0 else 8
    prof = [(spec["propeller"]["hub_d"] / 2 - 5, u0), (r, u0 + 25), (r, u1)]   # starts inside the hub: no gap
    prof += [(rd * math.cos(t), u1 + rd * math.sin(t)) for t in (math.radians(35), math.radians(65))] + [(8.0, apex)]
    if lod:
        prof = [(r, u0), (r, u1), (rd * math.cos(math.radians(50)), u1 + rd * math.sin(math.radians(50))), (8.0, apex)]
    prims.lathe(mb, H.p(0.0), BACK, [(a / 1000, b / 1000) for a, b in prof], seg, st["motor"], closed=False)
    if lod == 0:   # four mount arms out to the barrel (G)
        rin = spec["cylinder"]["d"] / 2 - spec["wall"]["t"]
        for k in range(4):
            a = 45.0 + 90.0 * k
            uc = u0 + ln * 0.55
            prims.beam(mb, H.p(uc) + radial(a) * (r / 1000), H.p(uc) + radial(a) * (rin / 1000), 0.03, 0.012, st["black"],
                       up=(1.0, 0.0, 0.0), skip_ends=True)


def propeller(mb, spec, H, st, lod):
    """The hub and 7 pitched blades. Each blade's tip corners sit on the tip circle 180/(2n) degrees either side of
    its centre line, so the part's bounds are centred on the shaft (a spinning part's check)."""
    pr = spec["propeller"]
    n, R, rh = pr["blades"], pr["d"] / 2, pr["hub_d"] / 2
    pitch = math.radians(pr["pitch_deg"])
    c = H.p(pr["u"])
    prims.cylinder(mb, c + Vector((0.07, 0.0, 0.0)), c - Vector((0.07, 0.0, 0.0)), rh / 1000, 10 if lod == 0 else 6,
                   st["prop"], caps=(True, True))
    delta = math.pi / (2 * n)
    t = 0.006
    for k in range(n):
        a = 360.0 * k / n
        er, et = radial(a), tangential(a)
        chord = et * math.cos(pitch) + Vector((1.0, 0.0, 0.0)) * math.sin(pitch)
        normal = er.cross(chord).normalized()
        ct = R * math.sin(delta) / math.cos(pitch)
        poly = [((rh - 10) / 1000, -0.05), ((R * math.cos(delta)) / 1000, -ct / 1000),
                ((R * math.cos(delta)) / 1000, ct / 1000), ((rh - 10) / 1000, 0.05)]
        if lod == 0:
            prims.prism(mb, poly, c - normal * (t / 2), er, chord, normal, t, st["prop"])
        else:   # a plate: its two faces
            prims.plate(mb, poly, c - normal * (t / 2), er, chord, normal, t, st["prop"])


def one(spec, what, pred):
    """The one fitting that matches, or a clear error naming what the spec is missing."""
    found = [f for f in spec["fittings"] if pred(f)]
    assert len(found) == 1, f"cse_super_lynx.json: expected one {what} fitting, found {len(found)}"
    return found[0]


def arc_block(mb, spec, H, f, style, lod):
    """A curved block on the barrel (the valve bank's manifold): swept round the clock range, its inner face following
    the taper at the first offset, its outer face at the second. The face against the skin is never seen and is left
    out. At LOD1, one box turned to the surface, its ends on the skin."""
    (ua, ub), (ca, cb), (oa, ob) = f["u"], f["clock"], f["off"]
    ra, rb = outer_radius(spec, ua), outer_radius(spec, ub)
    assert ra is not None and rb is not None, f"{f['name']}: the arc must lie on the barrel"
    if lod >= 1:
        half = math.radians(abs(cb - ca) / 2)
        mid, um = (ca + cb) / 2, (ua + ub) / 2
        rm = outer_radius(spec, um)
        chord = 2 * (rm + oa) * math.sin(half)
        depth = ob - oa
        centre = H.p(um) + radial(mid) * (((rm + oa) * math.cos(half) + depth / 2) / 1000)
        prims.obox(mb, centre, (Vector((-1.0, 0.0, 0.0)), tangential(mid), radial(mid)),
                   (abs(ub - ua) / 2000, chord / 2000, depth / 2000), style)
        return
    n = 8
    sgn = 1.0 if cb > ca else -1.0
    rows = []   # per step: (front-in, back-in, back-out, front-out)
    for k in range(n + 1):
        a = ca + (cb - ca) * k / n
        e = radial(a)
        rows.append(mb.verts_lift([H.p(ua) + e * ((ra + oa) / 1000), H.p(ub) + e * ((rb + oa) / 1000),
                                   H.p(ub) + e * ((rb + ob) / 1000), H.p(ua) + e * ((ra + ob) / 1000)]))
    for k in range(n):
        p, q = rows[k], rows[k + 1]
        a = ca + (cb - ca) * (k + 0.5) / n
        mb.face([p[3], p[2], q[2], q[3]], style, tuple(radial(a)))          # outside
        mb.face([p[0], p[3], q[3], q[0]], style, (1.0, 0.0, 0.0))           # front (toward the mouth)
        mb.face([p[1], p[2], q[2], q[1]], style, (-1.0, 0.0, 0.0))          # back
    mb.face(list(rows[0]), style, tuple(tangential(ca) * -sgn))
    mb.face(list(rows[-1]), style, tuple(tangential(cb) * sgn))


def lug(mb, f, H, st, hole):
    """The lifting lug: a D-shaped plate with its hole (LOD0 only)."""
    lat, t = f["lat"], f["t"]
    (cu, cv), rr = hole
    outer = f["poly"]
    ang = [math.atan2(v - cv, u - cu) for u, v in outer]
    order = sorted(range(len(outer)), key=lambda i: ang[i])
    outer = [outer[i] for i in order]
    inner = [(cu + rr * math.cos(ang[i]), cv + rr * math.sin(ang[i])) for i in order]
    n = len(outer)
    for s in (-1, 1):
        y = lat + s * t / 2
        o = mb.verts_lift([H.p(u, y, v) for u, v in outer])
        h = mb.verts_lift([H.p(u, y, v) for u, v in inner])
        for k in range(n):
            k1 = (k + 1) % n
            mb.face([o[k], o[k1], h[k1], h[k]], st["black"], (0.0, s, 0.0))
    for ring, sign in ((outer, 1.0), (inner, -1.0)):
        a = mb.verts_lift([H.p(u, lat - t / 2, v) for u, v in ring])
        b = mb.verts_lift([H.p(u, lat + t / 2, v) for u, v in ring])
        for k in range(n):
            k1 = (k + 1) % n
            mu, mv = (ring[k][0] + ring[k1][0]) / 2, (ring[k][1] + ring[k1][1]) / 2
            mb.face([a[k], a[k1], b[k1], b[k]], st["black"], tuple(H.d(mu - cu, 0.0, mv - cv) * sign))


def fittings(mb, spec, H, st, lod):
    scale = spec["tycoon"]["hose_scale_in_game"]
    h = one(spec, "lug hole", lambda f: f["kind"] == "tube" and f["colour"] == "hole")
    hole = ((h["pts"][0][0], h["pts"][0][2]), h["d"] / 2)
    for f in spec["fittings"]:
        col = f["colour"]
        if f["kind"] == "arc":
            arc_block(mb, spec, H, f, st[COLOUR[col]], lod)
            continue
        if f["kind"] == "prism":
            if lod == 0:   # the lifting lug: too small to read past 12 m
                lug(mb, f, H, st, hole)
            continue
        if f["kind"] == "box":
            if lod == 1 and max(f["size"]) < 60:
                continue
            a = f["clock"]
            axes = (Vector((-1.0, 0.0, 0.0)), tangential(a), radial(a))
            prims.obox(mb, H.p(*f["c"]), axes, tuple(x / 2000 for x in f["size"]), st[COLOUR[col]])
            continue
        if col == "hole":
            continue
        hose = col in HOSE
        d = f["d"] * (scale if hose else 1.0)
        pts = [H.p(*q) for q in f["pts"]]
        length = sum((b - a).length for a, b in zip(pts[:-1], pts[1:])) * 1000
        if lod == 1 and (d < 20 or (not hose and length < 100)):
            continue
        style = st["hose"] if col == "black" else st[COLOUR[col]]
        if f["name"] in POLISHED:
            style = st["chrome"]
        pts = route(pts, f.get("smooth", True), lod)
        if hose:
            pts = clear_of_barrel(pts, spec, H, d)
        if lod == 0:
            sides = 6 if d >= 40 else 5 if d >= 18 else 4 if d >= 11 else 3
        else:
            sides = 4 if d >= 40 else 3
        butt = f.get("cap") == "butt" and lod == 0
        if len(pts) == 2:
            prims.cylinder(mb, pts[0], pts[1], d / 2000, sides, style, caps=(butt, butt))
        else:
            prims.tube_path(mb, pts, d / 2000, sides, style, caps=butt)


def build(spec, lod, stage):
    st = styles(lod)
    H = Head(spec)
    a = Asset("cse_super_lynx_head")
    body = MeshBuilder()
    tris = {}

    def count(name, fn, *args):
        before = body.tri_count()
        fn(body, spec, H, st, lod, *args)
        tris[name] = body.tri_count() - before

    tp, fl = spec["taper"], spec["flare"]
    if lod == 3:   # a closed three-sided frustum, mouth to lip, flat on top: 8 triangles, never see-through
        r0, r1 = tp["d0"] / 2000, fl["d1"] / 2000
        a0 = H.p(tp["u0"])
        a1 = H.p(fl["u1"])
        ang = (60.0, 180.0, 300.0)
        f0 = body.verts_lift([a0 + radial(a) * r0 for a in ang])
        f1 = body.verts_lift([a1 + radial(a) * r1 for a in ang])
        for k in range(3):
            k1 = (k + 1) % 3
            body.face([f0[k], f0[k1], f1[k1], f1[k]], st["barrel"], tuple(radial(ang[k] + 60.0)))
        body.face(f0, st["barrel"], (1.0, 0.0, 0.0))
        body.face(f1, st["barrel"], (-1.0, 0.0, 0.0))
    else:
        count("barrel", barrel)
        count("guard", guard)
        if lod <= 1:
            count("ring", nozzle_ring)
            count("motor", motor)
            count("fittings", fittings)
    if lod <= 1:
        prop = MeshBuilder()
        propeller(prop, spec, H, st, lod)
        tris["propeller"] = prop.tri_count()
        a.parts["prop"] = prop
        a.pivots["prop"] = {"pos": tuple(H.p(spec["propeller"]["u"])), "axis": (1.0, 0.0, 0.0), "spin": True}

    a.body = body
    coupling = one(spec, "cam coupling", lambda f: f["name"] == "cam coupling")["pts"][-1]
    hole = one(spec, "lug hole", lambda f: f["colour"] == "hole")["pts"][0]
    a.sockets = {
        "pivot": (0.0, 0.0, 0.0),
        "nozzle": tuple(H.p(spec["ring"]["u"])),
        "hose": tuple(H.p(*coupling)),
        "lift": tuple(H.p(hole[0], 0.0, hole[2])),
    }
    a.dims.update({"lipD": fl["d1"], "ringD": spec["ring"]["outer_d"], "overall": spec["overall_len"],
                   "pivotU": spec["pivot"]["u"]})
    a.part_tris = tris
    a.budget_targets = {"head": TARGETS[lod]} if lod == 0 else {}
    total = body.tri_count() + tris.get("propeller", 0)
    print(f"cse_super_lynx_head LOD{lod}: " + ", ".join(f"{k} {v}" for k, v in tris.items())
          + f"; total {total} (target {TARGETS[lod]})", flush=True)
    if total > TARGETS[lod]:
        raise SystemExit(f"cse_super_lynx_head LOD{lod}: {total} triangles, over the head's share {TARGETS[lod]}")
    return a
