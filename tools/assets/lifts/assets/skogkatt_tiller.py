"""Skogkatt 800 groomer: the rear tiller on its hitch (task 4.33, build 4; Gate 2b). Built into skogkatt_800.

From the front back: the hitch arm from the hull (tiller_lift raises it), the tiller rolling on the arm's end
(tiller_roll) with its bracket and upright column, the two tall snow flaps standing behind the tracks (clear below, black above), the
black centre head, the red bar covers either side of it (the livery; the name is cut into their rear slopes, reading
from behind), the toothed shaft turning under them (tiller_drum, a spinning part), the comb carrier with its aluminium rail
and clamps, and the finisher mat trailing on the snow (5,506 mm across). A side finisher folds up at each end
(tiller_fin_*): a ribbed wing lying out toward the track with a toothed skirt.
The lift ram is a barrel on the hull's pin and a rod on the tiller's, each aimed at the other's pin by the game.
Sections are the side view's outlines, widths the plan's.
"""
import math

from liftkit import prims

import skogkatt_kit as kit
from skogkatt_kit import MM, U, V, W, P, part


def cat_lamp(mb, at, aim, r, st):
    import skogkatt_800 as cat   # the groomer's lamp (bezel and lens); imported here, as skogkatt_800 imports this module
    cat.lamp(mb, at, aim, r, st)

HEAD_Y = 202.0            # the centre head's half width (plan)
COVER_Y = (215.0, 2394.0)   # each cover, from the head out to its end plate (plan)
RAIL_Y, MAT_Y = 2570.0, 2753.0
MAT = [(-4345.0, 100.0), (-4441.0, 62.0), (-4548.0, 8.0), (-4552.0, 0.0), (-4389.0, 38.0), (-3940.0, 40.0), (-3940.0, 60.0), (-4345.0, 62.0)]
CARRIER = [(-4340.0, 205.0), (-4340.0, 100.0), (-4225.0, 105.0), (-4021.0, 190.0), (-3950.0, 296.0), (-4066.0, 304.0), (-4160.0, 311.0)]
NAME = "SKOGKATT"
NAME_Y = 1670.0          # the name's middle on each cover, outboard of its strap
FLAP_X = -3322.0         # the snow flaps stand here (the side view's long upright line)


def cover_section(spec, tol):
    """A cover's section [(x, z)]: the side view's arch from its rear foot over the top and down the front, closed
    along the bottom (open to the shaft in the machine; closed here, the shaft shows at the ends and when raised)."""
    s = spec["tiller"]["side"]
    line = [tuple(p) for p in s["cover"]]
    line = line[kit.near(line, (-4066, 304)):]
    return kit.rdp(line, tol) + [tuple(s["cover_inner"][-1])]


def head_outline(spec, tol):
    s = spec["tiller"]["side"]
    out = [tuple(p) for p in s["outline"]]
    i, j = kit.near(out, (-3376, 1026)), kit.near(out, (-3735, 679))
    top = out[min(i, j):max(i, j) + 1]
    return kit.rdp(top, tol) + [(-3533.0, 703.0), (-3452.0, 670.0), (-3374.0, 670.0)]


def cover_shell(spec, tol):
    """A cover's section as a shell: the arch, then back under it along the drawn inner line, so the shaft turns in a
    hollow you can see into when the tiller is raised. ([(x, z)], the arch's point count)."""
    s = spec["tiller"]["side"]
    line = [tuple(p) for p in s["cover"]]
    outer = kit.rdp(line[kit.near(line, (-4066, 304)):], tol)
    inner = kit.rdp([tuple(p) for p in s["cover_inner"]][::-1], 4.0 * tol)
    return outer + inner[:-1], len(outer)


def covers(roll, spec, st, lod):
    if lod == 0:
        sec, arch = cover_shell(spec, 6.0)
    else:
        sec = cover_section(spec, 24.0)
        arch = len(sec) - 1
    n = len(sec)
    # the name goes on the rear slope, as the real one's: the facets between these two points of the arch
    i0, i1 = kit.near(sec, (-4037, 388)), kit.near(sec, (-3773, 592))
    (x0, z0), (x1, z1) = sec[i0], sec[i1]
    ln = math.hypot(x1 - x0, z1 - z0)
    ex, ez = (x1 - x0) / ln, (z1 - z0) / ln
    proj = lambda q: (q[1], (q[0] - x0) * ex + (q[2] - z0) * ez)   # across the machine, and up the slope from its foot
    cx, cz = sum(p[0] for p in sec) / n, sum(p[1] for p in sec) / n
    high = 0.5 * ln
    for side in (1, -1):
        ya, yb = sorted((side * COVER_Y[0], side * COVER_Y[1]))
        mid = side * NAME_Y
        regs = [kit.region(k, poly) for k, poly in kit.lettering(NAME, (mid - 580.0, 0.5 * (ln - high)), (mid + 580.0, 0.5 * (ln - high)), high,
                                                                 "black", "cover")]
        faces = []
        for i in range(n):
            (xa, za), (xb, zb) = sec[i], sec[(i + 1) % n]
            nrm = (zb - za, 0.0, -(xb - xa))
            away = nrm[0] * (0.5 * (xa + xb) - cx) + nrm[2] * (0.5 * (za + zb) - cz) < 0
            if away != (lod == 0 and i >= arch - 1 and i < n - 1):   # the shell's underside faces the shaft
                nrm = (-nrm[0], 0.0, -nrm[2])
            quad = [(xa, ya, za), (xb, ya, zb), (xb, yb, zb), (xa, yb, za)]
            faces.append({"pts": quad, "key": "cover" if i < arch - 1 else "under", "n": nrm, "paint": lod == 0 and i0 <= i < i1})
        kit.emit(roll, kit.paint(faces, regs, proj=proj), st)   # read from behind the machine: left to right is toward its right
        # its end plate, down to the shaft's housing, and the cap against the head
        end = [(sec[0][0], 70.0)] + sec[:arch] + [(sec[arch][0], 70.0)]
        kit.slab_side(roll, end, side * COVER_Y[1], side * (COVER_Y[1] + 30.0), st["black"])
        roll.face(roll.verts_lift([P((x, side * COVER_Y[0], z)) for x, z in sec[:arch + 1]]), st["black"], (0.0, -float(side), 0.0))
        if lod == 0:   # the black strap over each cover
            grow = [(cx + (x - cx) * 1.035, cz + (z - cz) * 1.06) for x, z in sec[:arch]]
            kit.sweep(roll, [[(x, side * y, z) for x, z in grow] for y in sorted((700.0, 760.0), reverse=side < 0)], st["black"], closed=False,
                      caps=(False, False))


def frame(roll, spec, st, lod):
    """What carries the tiller: the bracket on the arm's end, the column, the cross beam, the comb carrier and its rail."""
    s = spec["tiller"]["side"]
    kit.slab_side(roll, [tuple(p) for p in s["bracket"]], -90.0, 90.0, st["frame"])
    kit.box(roll, (-3420.0, -150.0, 574.0), (-3374.0, 150.0, 1026.0), st["frame"])
    kit.box(roll, (-3530.0, -960.0, 600.0), (-3380.0, 960.0, 700.0), st["frame"])
    kit.slab_side(roll, CARRIER, -RAIL_Y, RAIL_Y, st["black"])
    kit.slab_side(roll, MAT, -MAT_Y, MAT_Y, st["mat"])
    kit.box(roll, (-4344.0, -RAIL_Y, 196.0), (-4231.0, RAIL_Y, 252.0), st["alu"], skip=("-2",))
    if lod > 0:
        return
    link = [(-3432.0, 1018.0), (-3562.0, 884.0), (-3573.0, 701.0), (-3540.0, 703.0), (-3535.0, 856.0), (-3420.0, 973.0)]
    for y in (-150.0, 130.0):
        kit.slab_side(roll, link, y, y + 20.0, st["frame"])
    pin = spec["tiller"]["pins"]["top_link"]
    kit.rod(roll, (pin[0], -165.0, pin[1]), (pin[0], 165.0, pin[1]), 17.0, 6, st["ram"])
    for clamp in spec["tiller"]["plan"]["clamps"]:   # the rail's clamps, reaching back onto the mat
        y = 0.5 * (clamp[0][1] + clamp[1][1])
        for side in (1, -1):
            kit.box(roll, (-4470.0, side * y - 22.0, 62.0), (-4320.0, side * y + 22.0, 98.0), st["alu"], skip=("-2",))
    # the pressure hoops from the rail over the covers to the beam
    hoop = [(-4285.0, 232.0), (-4250.0, 430.0), (-4075.0, 625.0), (-3800.0, 705.0), (-3520.0, 700.0)]
    for side in (1, -1):   # one thick hoop each half, inboard of the strap and the name (photographs)
        prims.tube_path(roll, [P((x, side * 470.0, z)) for x, _, z in kit.smooth([(x, 0.0, z) for x, z in hoop], 2)], 0.036, 8, st["alu"])


def head(roll, spec, st, lod):
    out = head_outline(spec, 10.0 if lod == 0 else 30.0)
    kit.slab_side(roll, out, -HEAD_Y, HEAD_Y, st["head"])
    if lod == 0:
        motor = kit.rdp([tuple(p) for p in spec["tiller"]["side"]["motor"]], 8.0)
        kit.slab_side(roll, motor, -110.0, 110.0, st["ram"])
        # the hose bundle: loops standing over the head, from its valve block forward to the column
        for k, (y, rise, lean) in enumerate(((-150.0, 520.0, -0.9), (-55.0, 640.0, -0.35), (50.0, 590.0, 0.3), (150.0, 470.0, 1.0))):
            path = []   # round loops of different heights, leaning out either side
            for n in range(11):
                t = n / 10.0
                arc = math.sin(math.pi * t) ** 0.6
                path.append((-3880.0 + 30.0 * k + (470.0 - 30.0 * k) * t - 60.0 * math.sin(2.0 * math.pi * t), y + lean * 260.0 * arc,
                             985.0 + 50.0 * t + rise * arc))
            prims.tube_path(roll, [P(q) for q in path], 0.027, 6, st["mat"])
        cat_lamp(roll, P((-3742.0, 0.0, 1120.0)), (-1.0, 0.0, 0.0), 0.060, st)   # the work lamp on the head, facing back
        kit.box(roll, (-3742.0, -75.0, 1040.0), (-3650.0, 75.0, 1190.0), st["black"])


def flaps(roll, spec, st, lod):
    """The two tall snow flaps behind the tracks: an upright sheet each, clear below and black above with its top
    corners cut, on a tube frame whose rail loops forward (the plan's curve)."""
    loop = [tuple(p) for p in spec["tiller"]["plan"]["flap"]]
    loop = kit.rdp(loop[:kit.near(loop, (-3318, 442)) + 1], 8.0 if lod == 0 else 30.0)
    ys = [p[1] for p in loop]
    y0, y1, split, top, cut = min(ys), max(ys), 655.0, 1010.0, 150.0
    for side in (1, -1):
        def sheet(poly, style):
            pts = [(y * MM, z * MM) for y, z in poly]
            prims.prism(roll, pts if side > 0 else [(-y, z) for y, z in pts][::-1], P((FLAP_X - 7.0, 0.0, 0.0)), V, W, U, 14.0 * MM, style)
        sheet([(y0, 345.0), (y1, 345.0), (y1, split), (y0, split)], st["clear"])
        sheet([(y0, split), (y1, split), (y1, top - cut), (y1 - cut, top), (y0 + cut, top), (y0, top - cut)], st["flap"])
        if lod == 0:
            prims.tube_path(roll, [P((x, side * y, split)) for x, y in loop], 0.020, 5, st["black"])
            for y in (y0 + 40.0, 0.5 * (y0 + y1), y1 - 40.0):
                prims.tube_path(roll, [P((FLAP_X + 24.0, side * y, 330.0)), P((FLAP_X + 24.0, side * y, top - cut))], 0.016, 4, st["black"])


def drum(parts, spec, st, lod):
    """The tiller shaft: a tube with rings of teeth, turning under the covers (a spinning part, true about its axle)."""
    d = part(parts, "tiller_drum")
    x, z = spec["tiller"]["pins"]["drum"]
    r = 120.0 if lod == 0 else 170.0
    for side in (1, -1):
        kit.rod(d, (x, side * 240.0, z), (x, side * 2385.0, z), r, 10 if lod == 0 else 6, st["shaft"])   # a bright steel tube
        if lod > 0:
            continue
        for k in range(15):
            y = side * (300.0 + 145.0 * k)
            for j in range(4):
                a = 0.5 * math.pi * j + (0.25 * math.pi if k % 2 else 0.0)
                ca, sa = math.cos(a), math.sin(a)
                tip = (x + 215.0 * ca, y, z + 215.0 * sa)
                base = [(x + 112.0 * ca - 30.0 * sa * u, y + 24.0 * v, z + 112.0 * sa + 30.0 * ca * u) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
                for i in range(4):
                    p0, p1 = base[i], base[(i + 1) % 4]
                    m = [0.5 * (p0[q] + p1[q]) - (x, y, z)[q] for q in range(3)]
                    d.face(d.verts_lift([P(p0), P(p1), P(tip)]), st["tooth"], (m[0] + ca * 20.0, m[1] * 4.0, m[2] + sa * 20.0))


def finishers(parts, spec, st, lod):
    t = spec["tiller"]
    plan = kit.rdp_closed([tuple(p) for p in t["plan"]["fin"]], 12.0 if lod == 0 else 40.0)
    hx, hy, hz = t["pins"]["fin_hinge"]
    for side, tag in ((1, "r"), (-1, "l")):
        f = part(parts, f"tiller_fin_{tag}")
        kit.slab_plan(f, [(x, side * y) for x, y in plan], 30.0, 85.0, st["flap"])
        kit.box(f, (hx - 40.0, min(side * (hy - 20.0), side * (hy + 60.0)), 60.0), (hx + 70.0, max(side * (hy - 20.0), side * (hy + 60.0)), hz + 30.0),
                st["black"])   # its arm down from the hinge on the tiller's end
        if lod > 0:
            continue
        a, b = (-3440.0, 2330.0), (-2790.0, 2950.0)   # the wing's long line; three ribs along it
        ln = math.dist(a, b)
        e, nrm = ((b[0] - a[0]) / ln, (b[1] - a[1]) / ln), (-(b[1] - a[1]) / ln, (b[0] - a[0]) / ln)
        for off, s0, s1 in ((-85.0, 0.12, 0.80), (0.0, 0.05, 0.97), (85.0, 0.30, 0.95)):
            q = [(a[0] + e[0] * ln * s + nrm[0] * (off + w), a[1] + e[1] * ln * s + nrm[1] * (off + w)) for s, w in ((s0, -18.0), (s1, -18.0), (s1, 18.0), (s0, 18.0))]
            kit.slab_plan(f, [(x, side * y) for x, y in q], 85.0, 108.0, st["flap"], caps=(False, True))
        s0, s1 = (-3460.0, side * 2453.0, 30.0), (-3270.0, side * 2908.0, 30.0)   # the toothed skirt on its trailing edge
        kit.zigzag(f, s0, s1, t["fin_teeth"], 27.0, st["flap"], (-(s1[1] - s0[1]) * side, (s1[0] - s0[0]) * side, 0.0))


def hitch(mb, parts, spec, st, lod):
    """The hitch arm (tiller_lift), the hull's brackets for it, and the lift ram."""
    pins = spec["tiller"]["pins"]
    ah, at_, rh, rt = pins["arm_hull"], pins["arm_tiller"], pins["ram_hull"], pins["ram_tiller"]
    arm = part(parts, "tiller_lift")
    kit.slab_plan(arm, [(ah[0] + 18.0, -160.0), (at_[0], -124.0), (at_[0], 124.0), (ah[0] + 18.0, 160.0)], 822.0, 978.0, st["frame"])
    sides = 8 if lod == 0 else 5
    kit.ram(part(parts, "tiller_ram"), part(parts, "tiller_rod"), (rh[0], 0.0, rh[1]), (rt[0], 0.0, rt[1]), 50.0, 545.0, 460.0, st, sides)
    for s in (1, -1):   # on the hull's rear: the arm's fork, and the ram's lugs under it
        kit.box(mb, (ah[0] - 60.0, s * 190.0 - 20.0, 800.0), (-2290.0, s * 190.0 + 20.0, 1000.0), st["hull"], skip=("+0",))
        kit.box(mb, (rh[0] - 55.0, s * 70.0 - 14.0, rh[1] - 60.0), (-2290.0, s * 70.0 + 14.0, rh[1] + 60.0), st["hull"], skip=("+0",))
    if lod == 0:
        kit.rod(mb, (ah[0], -215.0, ah[1]), (ah[0], 215.0, ah[1]), 30.0, 6, st["ram"])


def far(parts, spec, st):
    """LOD2: the tiller whole on its roll pivot, the hitch arm on its own."""
    roll, arm = part(parts, "tiller_roll"), part(parts, "tiller_lift")
    sec = cover_section(spec, 60.0)
    kit.slab_side(roll, sec, -COVER_Y[1], COVER_Y[1], st["cover"], cap_style=st["black"])
    kit.slab_side(roll, [(-4345.0, 100.0), (-4552.0, 0.0), (-3940.0, 40.0), (-3950.0, 296.0), (-4160.0, 311.0)], -MAT_Y, MAT_Y, st["mat"])
    kit.box(roll, (-4160.0, -HEAD_Y, 670.0), (-3380.0, HEAD_Y, 1040.0), st["head"], skip=("-2",))
    for s in (1, -1):
        kit.box(roll, (FLAP_X - 15.0, min(s * 442.0, s * 2214.0), 345.0), (FLAP_X + 15.0, max(s * 442.0, s * 2214.0), 1010.0), st["flap"], skip=("-2",))
    pins = spec["tiller"]["pins"]
    kit.box(arm, (pins["arm_tiller"][0] - 190.0, -124.0, 822.0), (pins["arm_hull"][0], 124.0, 978.0), st["frame"])


def pivots(spec):
    t = spec["tiller"]["pins"]
    lim = {p["name"]: p.get("range") for p in spec["pivots"]}
    ah, at_, rh, rt, dr, fh = t["arm_hull"], t["arm_tiller"], t["ram_hull"], t["ram_tiller"], t["drum"], t["fin_hinge"]
    pv = {
        "tiller_lift": {"pos": P((ah[0], 0.0, ah[1])), "axis": V, "limits": lim["tiller_lift"], "hinge": True},   # positive raises what trails the pin
        "tiller_roll": {"pos": P((at_[0], 0.0, at_[1])), "axis": U, "parent": "tiller_lift", "limits": lim["tiller_roll"], "hinge": True},
        "tiller_drum": {"pos": P((dr[0], 0.0, dr[1])), "axis": V, "parent": "tiller_roll", "spin": True},
        "tiller_fin_r": {"pos": P((fh[0], fh[1], fh[2])), "axis": U, "parent": "tiller_roll", "limits": lim["tiller_fin_r"], "hinge": True},
        "tiller_fin_l": {"pos": P((fh[0], -fh[1], fh[2])), "axis": (-1.0, 0.0, 0.0), "parent": "tiller_roll", "limits": lim["tiller_fin_l"], "hinge": True},
        "tiller_ram": {"pos": P((rh[0], 0.0, rh[1])), "axis": V, "aim": True, "aim_at": "tiller_ram_to", "hinge": True},
        "tiller_rod": {"pos": P((rt[0], 0.0, rt[1])), "axis": V, "parent": "tiller_roll", "aim": True, "aim_at": "tiller_rod_to", "hinge": True},
    }
    so = {"tiller_ram_to": P((rt[0], 0.0, rt[1])), "tiller_rod_to": P((rh[0], 0.0, rh[1]))}
    return pv, so, {"tiller_ram_to": "tiller_roll"}


def build(mb, parts, spec, st, lod):
    if lod >= 2:
        far(parts, spec, st)
        return
    roll = part(parts, "tiller_roll")
    covers(roll, spec, st, lod)
    frame(roll, spec, st, lod)
    head(roll, spec, st, lod)
    flaps(roll, spec, st, lod)
    drum(parts, spec, st, lod)
    finishers(parts, spec, st, lod)
    hitch(mb, parts, spec, st, lod)
