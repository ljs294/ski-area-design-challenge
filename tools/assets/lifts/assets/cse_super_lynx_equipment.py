"""CSE Super Lynx fan gun: the equipment every mount carries (task 4.33, build 2), and the part drawer the mounts share.

The same gun goes on a wheeled carriage or on a tower, with the same equipment (owner, 2026-11-29): the air compressor
lying across under a sloped stainless shield (a fan cowl, a finned motor with its terminal box, a bell housing, a drum
of ring fins, the compressor's body and a dark intake cap), a low stainless panel behind, the control box with its
isolator, buttons and e-stop, the hanger rail, the beacon on its mast, the work light, and the power cable to a red
plug. This module is a library, not an asset: a mount's builder (cse_super_lynx_carriage, later the tower) calls
build() with a `place` that puts the equipment's frame in its own.

Parts come from the "carriage" block of cse_super_lynx.json (mm; x forward, y the gun's right, z up; origin on the
ground under the head's pivot), each with a kind the drawer below knows: tube, rhs, box, wheel, plate, quad, loop, cyl,
lathe. That frame is the asset's own (U forward, V right, W up), so points map straight across with no flip.
"""
import math

from mathutils import Vector

from liftkit import prims
from liftkit.mesh import Style


def styles(lod):
    return {
        "galv": Style("galvanised", snow=0.3),
        "steel": Style("paint_grey", snow=0.2),
        "stainless": Style("machined", snow=0.3),        # tycoon: bright stainless
        "sheet": Style("aluminium", snow=0.5),           # the shield and panels: they hold snow
        "blue": Style("spring_blue", snow=0.2),
        "white": Style("white", snow=0.2),
        "alu": Style("aluminium", snow=0.2),             # the motor's fan cowl: bare cast aluminium
        "dark": Style("trim_dark", snow=0.2),            # the compressor's intake cap
        "red": Style("sheave_red", snow=0.1),
        "yellow": Style("safety_yellow", snow=0.1),
        "amber": Style("safety_yellow", snow=0.0),       # the beacon's lens
        "black": Style("paint_dark", snow=0.2),
        "rubber": Style("rubber", snow=0.2),
        "tyre": Style("rubber", snow=0.2),
        "rim": Style("aluminium", snow=0.1),             # silver rims
    }


class Place:
    """A part's frame (mm) to the asset's (m). The carriage uses it as it is; a tower passes its own offset."""

    def __init__(self, offset=(0.0, 0.0, 0.0)):
        self.o = Vector(offset)

    def p(self, q):
        return Vector((q[0] / 1000.0, q[1] / 1000.0, q[2] / 1000.0)) + self.o


U, V, W = Vector((1.0, 0.0, 0.0)), Vector((0.0, 1.0, 0.0)), Vector((0.0, 0.0, 1.0))
FACES = ("+0", "-0", "+1", "-1", "+2", "-2")

# sheets drawn in the sheet finish
SHEETS = ("shield plate", "shield lip", "rear panel", "rear panel top")
# box faces that are never seen (against the box they sit on): name's start -> faces left out. A part's own "only"
# list (the faces drawn) comes first.
HIDDEN = {"number plate": ("-0", "+0", "+1", "-2", "+2"), "label plate": ("-0", "+0", "+1", "-2", "+2")}
# ends that are open to view get a cap; ends buried in another part do not: name -> (first end, last end)
CAPS = {"kingpin cap": (False, True), "beacon": (False, True), "beacon base": (False, False),
        "power plug": (False, True), "plug collar": (True, False)}


def sides_for(d, lod):
    if lod:
        return 6 if d >= 200 else 5 if d >= 90 else 4 if d >= 40 else 3
    return 8 if d >= 200 else 6 if d >= 60 else 4 if d >= 20 else 3


def chaikin(pts):
    """One round of corner cutting on an open path, its ends kept: a kinked bend becomes a curve."""
    if len(pts) < 3:
        return pts
    out = [pts[0]]
    for i, (a, b) in enumerate(zip(pts[:-1], pts[1:])):
        if i > 0:
            out.append(a * 0.75 + b * 0.25)
        if i < len(pts) - 2:
            out.append(a * 0.25 + b * 0.75)
    out.append(pts[-1])
    return out


def revolve(mb, a, axis, profile, n, style, face="radial", flat=False, phase=0.0, round_all=False):
    """A turned surface: `profile` [(radius, distance along `axis` from `a`)] in metres swept in n steps. face: "radial"
    faces every band away from the axis (a tyre, a drum, fins); +1 or -1 faces it toward +axis or -axis (a dished rim).
    Bands are smooth-shaded unless `flat`; near-discs are flat unless `round_all` (a tyre's sidewall, which is one
    curved surface with its tread). Returns the rings of vertex indices, one a station."""
    ax = axis.normalized()
    _, ey, ez = prims.basis_along(ax)
    ang = [phase + 2 * math.pi * k / n for k in range(n)]
    rad = [ey * math.cos(t) + ez * math.sin(t) for t in ang]
    rings = [[mb.vert(tuple(a + ax * t + e * r)) for e in rad] for r, t in profile]
    tm = sum(t for _, t in profile) / len(profile)
    rm = sum(r for r, _ in profile) / len(profile)
    for j in range(len(profile) - 1):
        (r0, t0), (r1, t1) = profile[j], profile[j + 1]
        nr, nh = (t1 - t0), -(r1 - r0)
        ln = math.hypot(nr, nh)
        if ln < 1e-9:
            continue
        nr, nh = nr / ln, nh / ln
        if face == "radial":
            # away from the section's middle where that decides it (a tyre's sidewall, whose profile runs back along the
            # axle: away from the axis alone turned it inward, and the game culls it); else away from the axis
            away = nr * ((r0 + r1) / 2 - rm) + nh * ((t0 + t1) / 2 - tm)
            if abs(away) > 1e-6 and (t1 - t0) * (profile[-1][1] - profile[0][1]) < 0:
                flip = away < 0
            else:
                flip = nr < 0 if abs(nr) > 1e-6 else nh * ((t0 + t1) / 2 - tm) < 0
        else:
            flip = nh * face < 0 if abs(nh) > 1e-6 else nr < 0
        if flip:
            nr, nh = -nr, -nh
        st = style.but(smooth=not flat and (round_all or abs(nh) < 0.8))
        for k in range(n):
            k1 = (k + 1) % n
            mid = (rad[k] + rad[k1]).normalized()
            mb.face([rings[j][k], rings[j][k1], rings[j + 1][k1], rings[j + 1][k]], st, tuple(mid * nr + ax * nh))
    return rings


def wheel(mb, c, f, n, st, lod=0):
    """A smooth tyre on a dished silver rim, its axle along V (tycoon: smooth and big; owner 2026-11-30). A flat tread, a
    rounded shoulder and a smooth sidewall in to the bead; on each side a raised rim lip, the well, a flat centre disc
    and a dark bore; a bright hub cap on the sides in the part's `cap`. A vertex points straight down, so the tyre stands on
    the ground at its nominal radius. Far (lod 1): eight sides, a chamfered shoulder and a flat rim disc."""
    R, half, rr = f["d"] / 2000.0, f["w"] / 2000.0, f["rim_d"] / 2000.0
    down = -math.pi / 2     # basis_along(V) gives (-U, W): this angle points -W
    caps = [float(s) for s in f.get("cap", ())]
    if lod:
        prof = [(R * 0.86, -half), (R, -half * 0.62), (R, half * 0.62), (R * 0.86, half)]
        rings = revolve(mb, c, V, prof, n, st["tyre"], phase=down)
        for s, ring in ((-1.0, rings[0]), (1.0, rings[-1])):
            mb.face(list(ring), st["tyre"].but(smooth=False), tuple(V * s))
            if s in caps:   # the rim's disc on the side that is looked at
                disc = [c + V * (s * (half + 0.004)) + (W * math.sin(down + 2 * math.pi * k / n) - U * math.cos(down + 2 * math.pi * k / n)) * rr
                        for k in range(n)]
                mb.face(mb.verts_lift(disc), st["rim"].but(smooth=False), tuple(V * s))
        return
    bead = half * 0.81
    prof = [(rr, -bead), (R * 0.80, -half), (R * 0.955, -half * 0.78), (R, -half * 0.46),
            (R, half * 0.46), (R * 0.955, half * 0.78), (R * 0.80, half), (rr, bead)]
    revolve(mb, c, V, prof, n, st["tyre"], phase=down, round_all=True)
    m = n // 2
    rim = st["rim"]
    for s in (-1.0, 1.0):
        if s not in caps:   # the side toward the frame or the fork: a plain dish
            rings = revolve(mb, c, V, [(rr, s * bead), (rr - 0.027, s * (bead - 0.022))], n, rim, face=s, phase=down)
            mb.face(list(rings[-1]), rim.but(smooth=False), tuple(V * s))
            continue
        # the lip stands proud of the bead, then the well drops to the dish
        revolve(mb, c, V, [(rr, s * bead), (rr - 0.014, s * (bead + 0.009)), (rr - 0.027, s * (bead - 0.022))], n, rim,
                face=s, phase=down, round_all=True)
        # the dish at half the steps: its corners sit behind the well's wall, so no gap shows between the two
        ro = (rr - 0.027) / math.cos(math.pi / m)
        disc_t = bead - 0.011
        rings = revolve(mb, c, V, [(ro, s * (bead - 0.022)), (rr * 0.56, s * (bead - 0.022)), (rr * 0.53, s * disc_t),
                                   (rr * 0.36, s * disc_t)], m, rim, face=s, flat=True, phase=down)
        mb.face(list(rings[-1]), st["black"].but(smooth=False), tuple(V * s))      # the bore
        p0 = c + V * (s * (disc_t - 0.004))
        prims.cylinder(mb, p0, c + V * (s * (disc_t + 0.040)), rr * 0.2, 8, st["stainless"], caps=(False, True))   # the bright hub cap


def rhs_bent(mb, pts, d, style, ends):
    """A square section bent in a plane square to V (a side frame's leg, the castor's fork): one mitred ring a point,
    so the bends are clean corners and not overlapping blocks."""
    h = d / 2000.0
    rings = []
    for i, p in enumerate(pts):
        t_in = (p - pts[i - 1]).normalized() if i > 0 else None
        t_out = (pts[i + 1] - p).normalized() if i < len(pts) - 1 else None
        t = ((t_in or t_out) + (t_out or t_in)).normalized()
        nrm = V.cross(t).normalized()
        m = 1.0 if t_in is None or t_out is None else 1.0 / max(0.5, t_in.dot(t))
        rings.append((mb.verts_lift([p + V * h + nrm * h * m, p - V * h + nrm * h * m, p - V * h - nrm * h * m,
                                     p + V * h - nrm * h * m]), nrm))
    for (ra, na), (rb, nb) in zip(rings[:-1], rings[1:]):
        n2 = (na + nb).normalized()
        for k, out in enumerate((n2, -V, -n2, V)):
            k1 = (k + 1) % 4
            mb.face([ra[k], ra[k1], rb[k1], rb[k]], style, tuple(out))
    flat = style.but(smooth=False)
    if ends[0]:
        mb.face(list(rings[0][0]), flat, tuple(pts[0] - pts[1]))
    if ends[1]:
        mb.face(list(rings[-1][0]), flat, tuple(pts[-1] - pts[-2]))


def rhs(mb, pts, d, style, ends=(True, True)):
    """A square hollow section along a polyline: one box a segment, its faces square to the ground where it can be
    (a path bent in a plane square to V gets mitred corners instead); the path's two ends closed when `ends` says so."""
    if len(pts) > 2 and max(abs(q.y - pts[0].y) for q in pts) < 0.001:
        return rhs_bent(mb, pts, d, style, ends)
    n = len(pts) - 1
    for k in range(n):
        a, b = pts[k], pts[k + 1]
        x, y, z = prims.basis_along(b - a)
        skip = tuple(key for key, on in (("-0", k > 0 or not ends[0]), ("+0", k < n - 1 or not ends[1])) if on)
        prims.obox(mb, (a + b) / 2, (x, y, z), ((b - a).length / 2, d / 2000.0, d / 2000.0), style, skip)


def ribbed(mb, a, b, d, ribs, style):
    """A cylinder with fat ribs along it (a motor's cooling fins): its outline steps out and in round the axis."""
    _, ey, ez = prims.basis_along(b - a)
    n = 2 * ribs
    r_out, r_in = d / 2000.0, d / 2000.0 * 0.89
    rows = []
    for k in range(n):
        t = 2 * math.pi * (k + 0.5) / n
        e = ey * math.cos(t) + ez * math.sin(t)
        r = r_out if k % 2 == 0 else r_in
        rows.append((mb.vert(tuple(a + e * r)), mb.vert(tuple(b + e * r))))
    flat = style.but(smooth=False)
    for k in range(n):
        k1 = (k + 1) % n
        t = 2 * math.pi * (k + 1.0) / n
        mb.face([rows[k][0], rows[k1][0], rows[k1][1], rows[k][1]], flat, tuple(ey * math.cos(t) + ez * math.sin(t)))


def loop_points(f, P, n):
    c = f["c"]
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        if f.get("flat"):
            out.append(P.p((c[0] + f["a"] * math.cos(a), c[1] + f["b"] * math.sin(a), c[2])))
        else:
            out.append(P.p((c[0] + f["a"] * math.cos(a), c[1], c[2] + f["b"] * math.sin(a))))
    return out


def style_of(f, st):
    if f["name"] in SHEETS:
        return st["sheet"]
    return st[f["colour"]]


def draw(mb, f, P, st, lod=0):
    """One part at LOD0 (the near level): every kind the spec knows."""
    kind, name, s = f["kind"], f["name"], style_of(f, st)
    if kind == "wheel":
        wheel(mb, P.p(f["c"]), f, 18 if "front" in name else 14, st)   # the castor a little coarser: the count's last cut
    elif kind == "rhs":
        pts = [P.p(q) for q in f["pts"]]
        if f.get("smooth"):
            pts = chaikin(pts)
        rhs(mb, pts, f["d"], s, tuple(f.get("ends", (True, True))))
    elif kind == "tube":
        pts = [tuple(P.p(q)) for q in f["pts"]]
        d = f["d"]
        if "fillet" in f:   # its bends rounded
            radius, steps = f["fillet"]
            for i in range(len(pts) - 2, 0, -1):
                pts = prims.fillet(pts, i, radius / 1000.0, steps)
        pts = [Vector(q) for q in pts]
        caps = tuple(f.get("caps", CAPS.get(name, (False, False))))
        sides = f.get("sides", sides_for(d, 0))
        if len(pts) == 2:
            prims.cylinder(mb, pts[0], pts[1], d / 2000.0, sides, s, caps=caps)
        else:
            prims.tube_path(mb, pts, d / 2000.0, min(sides, 4), s, caps=False, smooth=True)
    elif kind == "cyl":
        a, b = (P.p(q) for q in f["pts"])
        d = f["d"]
        if f.get("face") or name.startswith("button"):   # a bolt head or a button: its face only, on what carries it
            on = b if f.get("face") else a + (b - a).normalized() * 0.002
            mb.face(mb.verts_lift(prims.ring_points(on, b - a, d / 2000.0, 6)), s.but(smooth=False), tuple(b - a))
        elif "ribs" in f:
            ribbed(mb, a, b, d, f["ribs"], s)
        else:
            caps = tuple(f.get("caps", CAPS.get(name, (False, True) if d >= 24 else (False, False))))
            prims.cylinder(mb, a, b, d / 2000.0, f.get("sides", sides_for(d, 0)), s, caps=caps)
    elif kind == "lathe":
        a, b = (P.p(q) for q in f["pts"])
        prof = [(r / 1000.0, t / 1000.0) for r, t in f["profile"]]
        rings = revolve(mb, a, b - a, prof, f["sides"], s, flat=bool(f.get("flat")))
        for ring, col, out in zip((rings[0], rings[-1]), f.get("cap", (None, None)), (a - b, b - a)):
            if col:
                mb.face(list(ring), st[col].but(smooth=False), tuple(out))
    elif kind == "box":
        ph = math.radians(f.get("pitch", 0.0))
        ex = U * math.cos(ph) + W * math.sin(ph)
        ez = W * math.cos(ph) - U * math.sin(ph)
        if "only" in f:
            skip = tuple(k for k in FACES if k not in f["only"])
        else:
            skip = next((v for k, v in HIDDEN.items() if name.startswith(k)), ())
        prims.obox(mb, P.p(f["c"]), (ex, V, ez), tuple(v / 2000.0 for v in f["size"]), s, skip)
    elif kind == "plate":
        poly = [(u / 1000.0, v / 1000.0) for u, v in f["poly"]]
        o = P.p((0.0, f["y"] - f["t"] / 2.0, 0.0))
        if f["t"] <= 12:   # thin: its two faces only
            prims.plate(mb, poly, o, U, W, V, f["t"] / 1000.0, s)
        else:
            prims.prism(mb, poly, o, U, W, V, f["t"] / 1000.0, s)
    elif kind == "quad":
        pts = [P.p(q) for q in f["pts"]]
        n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
        if n.z < 0:
            n = -n
        h = n * (f["t"] / 2000.0)
        prims.quad(mb, [q + h for q in pts], s, n)
        prims.quad(mb, [q - h for q in pts], s, -n)
    elif kind == "loop":
        prims.tube_path(mb, loop_points(f, P, f.get("n", 8)), f["d"] / 2000.0, 3, s, closed=True, smooth=True)
    else:
        raise SystemExit(f"cse_super_lynx: no drawer for a {kind} ({name})")


def skipped(f):
    """Parts not drawn at any level: those buried inside others."""
    return bool(f.get("buried"))


def find(parts, name):
    found = [f for f in parts if f["name"] == name]
    assert len(found) == 1, f"cse_super_lynx.json carriage: expected one part named {name}, found {len(found)}"
    return found[0]


def far(mb, parts, P, st, lod):
    """The equipment at LOD1 (to 40 m): the compressor as three cylinders (cowl, motor and body, intake cap) with the
    terminal box, the shield and panel, the control box and the beacon. Nothing smaller."""
    cowl, body, cap = (find(parts, n) for n in ("fan cowl", "compressor body", "intake cap"))
    y0, y1 = P.p(cowl["pts"][1]), P.p(cowl["pts"][0])
    y2, y3 = P.p(body["pts"][1]), P.p(cap["pts"][1])
    r = body["d"] / 2000.0
    prims.cylinder(mb, y0, y1, r * 0.9, 5, st["alu"], caps=(True, False))
    prims.cylinder(mb, y1, y2, r, 5, st["blue"], caps=(False, False))
    prims.cylinder(mb, y2, y3, r, 5, st["dark"], caps=(False, True), r1=r * 0.5)
    draw(mb, find(parts, "motor terminal box"), P, st)
    for name in ("shield plate", "rear panel top"):
        draw(mb, find(parts, name), P, st)
    for name in ("rear panel", "control box"):
        f = find(parts, name)
        prims.obox(mb, P.p(f["c"]), (U, V, W), tuple(v / 2000.0 for v in f["size"]), style_of(f, st), skip=("-2",))
    for name in ("e-stop", "number plate"):   # the box's two accents stay: a red and a black patch on its face
        f = find(parts, name)
        c = P.p(f["pts"][0] if "pts" in f else f["c"]) - V * 0.006
        h = (f["d"] / 2000.0 * 1.2, f["d"] / 2000.0 * 1.2) if "pts" in f else (f["size"][0] / 2000.0, f["size"][2] / 2000.0)
        prims.quad(mb, [c - U * h[0] - W * h[1], c + U * h[0] - W * h[1], c + U * h[0] + W * h[1], c - U * h[0] + W * h[1]],
                   style_of(f, st).but(smooth=False), -V)
    f = find(parts, "beacon")
    prims.cylinder(mb, P.p(find(parts, "beacon mast")["pts"][0]), P.p(f["pts"][0]), 0.02, 3, st["steel"], caps=(False, False))
    prims.cylinder(mb, P.p(f["pts"][0]), P.p(f["pts"][1]), f["d"] / 2000.0, 5, st["amber"], caps=(False, True))


def build(mb, spec, st, lod, place, tris=None):
    """The equipment into `mb` for one LOD. LOD0: every part; LOD1: the big shapes; LOD2: the control box alone (the
    mount draws the rest of its silhouette). Returns the triangles added; counts per part go in `tris` when given."""
    parts = [f for f in spec["carriage"]["parts"] if f["group"] == "equipment"]
    before = mb.tri_count()
    if lod == 0:
        for f in parts:
            if skipped(f):
                continue
            t0 = mb.tri_count()
            draw(mb, f, place, st)
            if tris is not None:
                tris[f["name"]] = mb.tri_count() - t0
    elif lod == 1:
        far(mb, parts, place, st, lod)
    elif lod == 2:
        f = find(parts, "control box")
        prims.obox(mb, place.p(f["c"]), (U, V, W), tuple(v / 2000.0 for v in f["size"]), style_of(f, st),
                   skip=("-2", "+1", "-0", "+0"))   # its outer face and its top
    return mb.tri_count() - before
