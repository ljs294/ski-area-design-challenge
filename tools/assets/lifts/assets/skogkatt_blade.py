"""Skogkatt 800 groomer: the front blade and its push frame (task 4.33, build 4; Gate 2b). Built into skogkatt_800.

The blade is a concave mouldboard under a forward-leaning mesh guard with a flat mesh shelf on top, a saw-toothed wear
edge along the bottom, and a folding wing at each end (5,950 mm open, about 5,070 folded forward by 45.3 degrees).
Its section is the side view's outline; the wings taper from 1,207 mm tall at the hinge to 883 at the tip, as measured.

The push frame is a three-point linkage, as the drawing's pins give it:
  blade_lift    two stepped push arms from the hull (pin A) to the yoke (pin C), with a cross tube carrying the lift
                rams' lugs (pin F); turns about A.
  blade_level   the yoke: turns about C against the arms, so the blade stays upright as it lifts (the game follows the
                spec's linkage table; the two upper links, hull pin B to yoke pin D, are what hold it on the machine).
  blade_angle   the yoke's joint (left and right), blade_tilt the blade itself on it (rolling about the machine's line).
  blade_wing_*  the wings on their hinges, open at rest.
  rams          each a barrel on one pin and a rod on the other, both aimed by the game at the other's pin (pivot "aim",
                "aimAt" the socket): the two lift rams (one part a pair, their motion is in one plane), the upper links,
                and each wing's ram.
Every angle is positive the way its name says (lift up, wings fold forward).
"""
import math

from liftkit import prims

import skogkatt_kit as kit
from skogkatt_kit import MM, U, V, W, P, part, turn

LINK_Y = 343.0        # the upper links and the lift rams, either side of the centreline (the plan's long members)
ARM_Y = (458.0, 706.0)   # the push arms splay from the hull to the yoke (the plan's arm, carried to both pins)
RAM_Z = 420.0         # the wing rams' height behind the blade (not drawn in the side view)
BACK, WING_BACK = 3870.0, 3941.0


def section(xb, k, zt, lod):
    """The blade's section [(x, z)] with its back at xb, its depth scaled by k and its guard's top at zt; from the back
    plate's foot upward and round the front."""
    g = max(0.0, (zt - 800.0) / 407.0)
    f = lambda d: xb + d * k
    if lod == 0:   # the mouldboard alone: up close the guard over it is a grid of bars (guard())
        return [(xb, 85.0), (xb, 783.0), (f(161), 783.0 + 61.0 * g), (f(105), 690.0), (f(96), 500.0), (f(115), 344.0), (f(170), 200.0),
                (f(232), 95.0), (f(240), 67.0)]
    if lod == 1:
        return [(xb, 85.0), (xb, 783.0), (f(177), zt), (f(348), zt), (f(161), 783.0 + 61.0 * g), (f(96), 500.0), (f(170), 200.0), (f(240), 67.0)]
    return [(xb, 85.0), (xb, 783.0), (f(177), zt), (f(348), zt), (f(96), 500.0), (f(240), 67.0)]


def section_styles(st, lod):
    b, m, e = st["blade"], st["mesh"], st["edge"]
    face = st["blade_face"]
    if lod == 0:   # the face in two near-blacks, band by band: its stepped ribs
        return [b, b, face, st["blade_face2"], face, st["blade_face2"], face, e, b]
    if lod == 1:
        return [b, m, m, m, face, face, face, b]
    return [b, m, m, m, b, b]


def wing_top(y):
    """A wing's top along it: 1,207 mm at the hinge falling to 883 at the tip (the side view's sloping edge)."""
    return 1207.0 - 324.0 * min(1.0, max(0.0, (abs(y) - 1783.0) / 1207.0))


def wing_stations(lod, side):
    """The open wing's sections out from its root, (x, y, z) mm: the folded outline of the plan turned back about the
    hinge. Its root is cut on the slant the hinge needs (the front skin meets the centre section's, the back stands
    off), it runs straight for 240 mm, then sweeps back to a chamfered tip."""
    def sec(xb, k, y_back, y_front):
        pts = section(xb, k, wing_top(0.5 * (y_back + y_front)), lod)
        depth = 348.0 * k
        return [(x, side * (y_back + (y_front - y_back) * max(0.0, x - xb) / depth), z) for x, z in pts]
    return [sec(WING_BACK, 0.977, 1721.0, 1647.0), sec(WING_BACK, 0.983, 1884.0, 1884.0), sec(WING_BACK, 0.612, 2791.0, 2814.0),
            sec(4096.0, 0.045, 2972.0, 2980.0)]


def centre_stations(lod):
    """The centre section: whole to 1,415 mm either side, then cut back on the slant to its front skin at 1,608."""
    def sec(xb, k, y):
        return [(x, y, z) for x, z in section(xb, k, 1207.0, lod)]
    return [sec(4240.0, 0.124, -1608.0), sec(4016.0, 0.606, -1502.0), sec(BACK, 1.0, -1415.0), sec(BACK, 1.0, 1415.0), sec(4016.0, 0.606, 1502.0),
            sec(4240.0, 0.124, 1608.0)]


def sheet(xb, k, zt):
    """The guard's sheet in a section: its foot on the mouldboard's top and its head, (x, z)."""
    g = max(0.0, (zt - 800.0) / 407.0)
    return (xb + 161.0 * k, 783.0 + 61.0 * g), (xb + 340.0 * k, zt)


def strip(mb, p, q, across, half, style, n):
    """A flat bar from p to q (mm), `half` wide either side along `across`, seen from both faces."""
    pts = [tuple(p[i] - across[i] * half for i in range(3)), tuple(q[i] - across[i] * half for i in range(3)),
           tuple(q[i] + across[i] * half for i in range(3)), tuple(p[i] + across[i] * half for i in range(3))]
    for sign in (1.0, -1.0):
        mb.face(mb.verts_lift([P(v) for v in pts]), style, tuple(sign * v for v in n))


def lattice(mb, a0, a1, b0, b1, rows, cols, style):
    """The guard's perforated sheet as a grid of bars you can see through: between the foot and head at one end (a0, a1)
    and at the other (b0, b1); rows inner bars along it, cols bays."""
    mix = lambda u, v, t: tuple(u[i] + (v[i] - u[i]) * t for i in range(3))
    e1, e2 = [b0[i] - a0[i] for i in range(3)], [a1[i] - a0[i] for i in range(3)]
    n = kit.cross(e1, e2)
    d = math.sqrt(sum(v * v for v in n)) or 1e-9
    n = [v / d for v in n]
    if n[0] < 0:
        n = [-v for v in n]
    unit = lambda v: [c / (math.sqrt(sum(c * c for c in v)) or 1e-9) for c in v]
    up, along = unit(e2), unit(e1)
    for r in range(rows + 2):
        t = r / (rows + 1.0)
        edge = r in (0, rows + 1)
        strip(mb, mix(a0, a1, t), mix(b0, b1, t), up, 24.0 if edge else 13.0, style, n)
    for c in range(cols + 1):
        t = c / float(cols)
        strip(mb, mix(a0, b0, t), mix(a1, b1, t), along, 13.0, style, n)


def guard(parts, spec, st):
    """The mesh guard over the mouldboard, up close: bars, a shelf along the top, a gusset at each rib the plan draws."""
    tilt = part(parts, "blade_tilt")
    (fx, fz), (hx, hz) = sheet(BACK, 1.0, 1207.0)
    lattice(tilt, (fx, -1415.0, fz), (hx, -1415.0, hz), (fx, 1415.0, fz), (hx, 1415.0, hz), 2, 24, st["mesh"])
    kit.box(tilt, (BACK + 177.0, -1415.0, 1195.0), (BACK + 348.0, 1415.0, 1207.0), st["mesh"])
    for line in spec["blade"]["plan"]["ribs"]:
        y = abs(line[0][1])
        for s in (1, -1):
            kit.slab_side(tilt, [(fx - 12.0, fz), (hx - 6.0, 1195.0), (BACK + 185.0, 1195.0), (BACK + 12.0, 792.0)], s * y - 9.0, s * y + 9.0, st["trim"])
    (ex, ez), (gx, gz) = sheet(4016.0, 0.606, 1207.0)
    for s in (1, -1):   # the bay over the centre section's slanted end
        lattice(tilt, (fx, s * 1415.0, fz), (hx, s * 1415.0, hz), (ex, s * 1502.0, ez), (gx, s * 1502.0, gz), 2, 1, st["mesh"])
        kit.box(tilt, (4238.0, min(s * 1600.0, s * 1730.0), 110.0), (4250.0, max(s * 1600.0, s * 1730.0), 830.0), st["mat"])   # the rubber flap over the hinge's gap
        wing = part(parts, f"blade_wing_{'r' if s > 0 else 'l'}")
        row = []
        for xb, k, y_back, y_front in ((WING_BACK, 0.977, 1721.0, 1647.0), (WING_BACK, 0.983, 1884.0, 1884.0), (WING_BACK, 0.612, 2791.0, 2814.0)):
            foot, head = sheet(xb, k, wing_top(0.5 * (y_back + y_front)))
            yy = lambda x: s * (y_back + (y_front - y_back) * max(0.0, x - xb) / (348.0 * k))
            row.append(((foot[0], yy(foot[0]), foot[1]), (head[0], yy(head[0]), head[1])))
        lattice(wing, row[0][0], row[0][1], row[1][0], row[1][1], 2, 2, st["mesh"])
        lattice(wing, row[1][0], row[1][1], row[2][0], row[2][1], 1, 8, st["mesh"])
        # the wing's end plate, raked forward
        kit.slab_side(wing, [(4086.0, 70.0), (4330.0, 70.0), (4296.0, 470.0), (4150.0, 883.0), (4086.0, 883.0)], s * 2975.0 - 8.0, s * 2975.0 + 8.0,
                      st["blade"])
    for y in (-1250.0, -600.0, 600.0, 1250.0):   # the back's upright ribs
        kit.slab_side(tilt, [(BACK, 100.0), (BACK, 775.0), (BACK - 105.0, 560.0), (BACK - 105.0, 170.0)], y - 9.0, y + 9.0, st["blade"])


def blade(parts, spec, st, lod):
    b = spec["blade"]
    tilt = part(parts, "blade_tilt")
    sty = section_styles(st, lod)
    kit.sweep(tilt, centre_stations(lod), sty, cap_style=st["blade"])
    kit.box(tilt, (3800.0, -850.0, 150.0), (BACK + 4.0, 850.0, 560.0), st["blade"], skip=("+0",))   # the mounting frame behind it
    for side in (1, -1):
        wing = part(parts, f"blade_wing_{'r' if side > 0 else 'l'}")
        stations = wing_stations(lod, side)
        kit.sweep(wing, stations if side > 0 else stations[::-1], sty, cap_style=st["blade"])
        # the ram's lug plates: one on the blade's back, one on the wing's
        lug_b = [tuple(p) for p in b["plan"]["ram_lug"]] + [(BACK, 1554.0), (BACK, 1109.0)]
        lug_w = [(WING_BACK, 1790.0)] + [tuple(p) for p in b["plan"]["wing_lug"]][::-1] + [(3814.0, 2133.0), (WING_BACK, 2150.0)]
        if lod == 0:
            kit.slab_plan(tilt, [(x, side * y) for x, y in kit.rdp(lug_b, 12.0)], RAM_Z - 30.0, RAM_Z + 30.0, st["blade"])
            kit.slab_plan(wing, [(x, side * y) for x, y in kit.rdp(lug_w, 12.0)], RAM_Z - 30.0, RAM_Z + 30.0, st["blade"])
            hx, hy = b["pins"]["hinge"]
            kit.rod(wing, (hx - 40.0, side * (hy - 80.0), 150.0), (hx - 40.0, side * (hy - 80.0), 900.0), 28.0, 6, st["ram"])   # the hinge pin
            # the saw-toothed wear edge, 18 teeth as counted: small dark teeth, as photographed
            s0, s2 = stations[0], stations[2]
            kit.zigzag(wing, (s0[-1][0], side * 1650.0, 67.0), (s2[-1][0], side * 2805.0, 67.0), b["teeth_per_wing"], 42.0, st["ram"], U)
    if lod == 0:
        kit.zigzag(tilt, (BACK + 240.0, -1415.0, 67.0), (BACK + 240.0, 1415.0, 67.0), 46, 42.0, st["ram"], U)
        guard(parts, spec, st)


def frame(parts, spec, st, lod):
    """The push frame: arms, yoke, joint, links and rams."""
    pins = {k: tuple(v) for k, v in spec["blade"]["pins"].items()}
    A, B, C, D, E, F = (pins[k] for k in "ABCDEF")
    sides = 8 if lod == 0 else 5
    lift, level, angle = part(parts, "blade_lift"), part(parts, "blade_level"), part(parts, "blade_angle")
    for s in (1, -1):
        a, c = (A[0], s * ARM_Y[0], A[1]), (C[0], s * ARM_Y[1], C[1])
        mid = kit.along(a, c, 280.0)
        kit.rod(lift, kit.along(a, c, -30.0), mid, 42.0, sides, st["ram"])                 # the arm's slim hull end, as drawn
        kit.rod(lift, mid, kit.along(c, a, -30.0), 72.0, sides, st["frame"])               # and its thick barrel to the yoke
        if lod == 0:
            kit.rod(lift, (a[0], a[1] - 60.0, a[2]), (a[0], a[1] + 60.0, a[2]), 34.0, 6, st["ram"])   # its eye on the hull's pin
            kit.box(lift, (F[0] - 34.0, s * LINK_Y - 62.0, 330.0), (F[0] + 34.0, s * LINK_Y + 62.0, F[1] + 36.0), st["frame"], skip=("-2",))   # the ram's lug
    y_tube = ARM_Y[0] + (ARM_Y[1] - ARM_Y[0]) * (F[0] - A[0]) / (C[0] - A[0])
    kit.rod(lift, (F[0], -y_tube, 318.0), (F[0], y_tube, 318.0), 52.0, sides, st["frame"], caps=(False, False))   # the cross tube under the rams
    # the yoke: two tall side plates, a beam through the arms' pins, a tube through the links', the level ram between
    plate = [tuple(p) for p in spec["blade"]["side"]["yoke"]]
    for s in (1, -1):
        kit.slab_side(level, plate, s * 385.0, s * 415.0, st["frame"])
    kit.box(level, (C[0] - 42.0, -(ARM_Y[1] + 40.0), C[1] - 42.0), (C[0] + 42.0, ARM_Y[1] + 40.0, C[1] + 42.0), st["frame"])
    kit.rod(level, (D[0], -415.0, D[1]), (D[0], 415.0, D[1]), 30.0, sides, st["ram"])
    if lod == 0:
        kit.box(level, (D[0] - 30.0, -415.0, D[1] - 30.0), (3700.0, -385.0, D[1] + 30.0), st["frame"])
        kit.box(level, (D[0] - 30.0, 385.0, D[1] - 30.0), (3700.0, 415.0, D[1] + 30.0), st["frame"])
        kit.rod(level, (C[0], 0.0, 480.0), (C[0], 0.0, 672.0), 45.0, 8, st["ram"])
        kit.rod(level, (C[0], 0.0, C[1] + 30.0), (C[0], 0.0, D[1] - 20.0), 20.0, 6, st["chrome"], caps=(False, False))
    # the joint: the barrel the blade rolls on, on its upright pin
    j = pins["joint"]
    kit.rod(angle, (3636.0, 0.0, j[1] + 3.0), (3806.0, 0.0, j[1] + 3.0), 48.0, sides, st["ram"])
    if lod == 0:
        kit.rod(angle, (j[0], 0.0, j[1] - 80.0), (j[0], 0.0, j[1] + 90.0), 36.0, 6, st["ram"])
    # links and rams
    link, ramb, ramr = part(parts, "blade_link"), part(parts, "blade_ram"), part(parts, "blade_rod")
    for s in (1, -1):
        b3, d3 = (B[0], s * LINK_Y, B[1]), (D[0], s * LINK_Y, D[1])
        kit.rod(link, kit.along(b3, d3, -8.0), kit.along(b3, d3, 579.0), 42.0, sides, st["ram"])
        kit.rod(link, kit.along(b3, d3, 579.0), d3, 22.0, max(5, sides - 2), st["chrome"], caps=(False, False))
        kit.ram(ramb, ramr, (E[0], s * LINK_Y, E[1]), (F[0], s * LINK_Y, F[1]), 46.0, 582.0, 420.0, st, sides)
        if lod == 0:   # the hoses looping from the hull's nose over to the blade: they ride with the upper links, whose two
            for dy, lift in ((105.0, 0.0), (165.0, -55.0)):   # ends keep their distance, so neither end pulls off
                y = s * (LINK_Y - dy)
                path = [(B[0] + 20.0, y, B[1] + 70.0), (2990.0, y, 1050.0 + lift), (3330.0, y, 1235.0 + lift), (3600.0, y, 1270.0 + lift),
                        (3760.0, y, 1130.0 + lift), (D[0] + 150.0, y, D[1] + 90.0)]
                prims.tube_path(link, [P(q) for q in kit.smooth(path, 3)], 0.026, 6, st["hose"])
        r, l = pins["wing_ram"], pins["wing_lug"]
        tag = "r" if s > 0 else "l"
        kit.ram(part(parts, f"wing_ram_{tag}"), part(parts, f"wing_rod_{tag}"), (r[0], s * r[1], RAM_Z), (l[0], s * l[1], RAM_Z), 40.0, 435.0,
                400.0, st, sides)


def mounts(mb, spec, st):
    """On the hull: the block the push arms pin to, under the cab's nose."""
    A = spec["blade"]["pins"]["A"]
    blk = [tuple(p) for p in spec["blade"]["side"]["block"]]
    x0, x1 = min(p[0] for p in blk), max(p[0] for p in blk)
    z0, z1 = min(p[1] for p in blk), max(p[1] for p in blk)
    kit.box(mb, (2260.0, -(ARM_Y[0] + 90.0), z0), (x1, ARM_Y[0] + 90.0, z1), st["hull"], skip=("-0",))
    for s in (1, -1):
        for dy in (-75.0, 75.0):   # the fork each arm's eye sits in
            kit.box(mb, (x1 - 10.0, s * ARM_Y[0] + dy - 12.0, A[1] - 45.0), (A[0] + 45.0, s * ARM_Y[0] + dy + 12.0, A[1] + 45.0), st["hull"], skip=("-0",))


def far(parts, spec, st):
    """LOD2: the blade whole on the yoke's pivot (so it lifts upright), the two arms on theirs."""
    pins = spec["blade"]["pins"]
    A, C = pins["A"], pins["C"]
    level, lift = part(parts, "blade_level"), part(parts, "blade_lift")
    sty = section_styles(st, 2)

    def sec(xb, k, y, zt):
        return [(x, y, z) for x, z in section(xb, k, zt, 2)]
    kit.sweep(level, [sec(4096.0, 0.1, -2975.0, 883.0), sec(BACK, 1.0, -1884.0, 1207.0), sec(BACK, 1.0, 1884.0, 1207.0), sec(4096.0, 0.1, 2975.0, 883.0)],
              sty, cap_style=st["blade"])
    for s in (1, -1):
        a, c = (A[0], s * ARM_Y[0], A[1]), (C[0] + 280.0, s * ARM_Y[1], C[1])
        prims.cylinder(lift, P(a), P(c), 0.06, 4, st["frame"], caps=(False, False))


def pivots(spec):
    """The blade's pivots and the sockets its aimed parts point at: (pivots, sockets, socket parents)."""
    pins = {k: tuple(v) for k, v in spec["blade"]["pins"].items()}
    A, B, C, D, E, F, j, h, r, l = (pins[k] for k in ("A", "B", "C", "D", "E", "F", "joint", "hinge", "wing_ram", "wing_lug"))
    lim = {p["name"]: p.get("range") for p in spec["pivots"]}
    up = (0.0, -1.0, 0.0)   # about this, a positive turn lifts what stands ahead of the pin
    pv = {
        "blade_lift": {"pos": P((A[0], 0.0, A[1])), "axis": up, "limits": lim["blade_lift"], "hinge": True},
        "blade_level": {"pos": P((C[0], 0.0, C[1])), "axis": up, "parent": "blade_lift", "limits": lim["blade_level"], "hinge": True},
        "blade_angle": {"pos": P((j[0], 0.0, j[1])), "axis": W, "parent": "blade_level", "limits": lim["blade_angle"], "hinge": True},
        "blade_tilt": {"pos": P((j[0], 0.0, j[1])), "axis": U, "parent": "blade_angle", "limits": lim["blade_tilt"], "hinge": True},
        "blade_link": {"pos": P((B[0], 0.0, B[1])), "axis": up, "aim": True, "aim_at": "blade_link_to", "hinge": True},
        "blade_ram": {"pos": P((E[0], 0.0, E[1])), "axis": up, "aim": True, "aim_at": "blade_ram_to", "hinge": True},
        "blade_rod": {"pos": P((F[0], 0.0, F[1])), "axis": up, "parent": "blade_lift", "aim": True, "aim_at": "blade_rod_to", "hinge": True},
    }
    so = {"blade_link_to": P((D[0], 0.0, D[1])), "blade_ram_to": P((F[0], 0.0, F[1])), "blade_rod_to": P((E[0], 0.0, E[1]))}
    sp = {"blade_link_to": "blade_level", "blade_ram_to": "blade_lift"}
    fold = lim["blade_wing_r"]
    for s, tag in ((1, "r"), (-1, "l")):
        pv[f"blade_wing_{tag}"] = {"pos": P((h[0], s * h[1], 500.0)), "axis": (0.0, 0.0, -float(s)), "parent": "blade_tilt", "limits": fold,
                                   "hinge": True}
        pv[f"wing_ram_{tag}"] = {"pos": P((r[0], s * r[1], RAM_Z)), "axis": W, "parent": "blade_tilt", "aim": True, "aim_at": f"wing_ram_to_{tag}",
                                 "hinge": True}
        pv[f"wing_rod_{tag}"] = {"pos": P((l[0], s * l[1], RAM_Z)), "axis": W, "parent": f"blade_wing_{tag}", "aim": True,
                                 "aim_at": f"wing_rod_to_{tag}", "hinge": True}
        so[f"wing_ram_to_{tag}"], sp[f"wing_ram_to_{tag}"] = P((l[0], s * l[1], RAM_Z)), f"blade_wing_{tag}"
        so[f"wing_rod_to_{tag}"], sp[f"wing_rod_to_{tag}"] = P((r[0], s * r[1], RAM_Z)), "blade_tilt"
    return pv, so, sp


def build(mb, parts, spec, st, lod):
    if lod >= 2:
        far(parts, spec, st)
        return
    blade(parts, spec, st, lod)
    frame(parts, spec, st, lod)
    mounts(mb, spec, st)
