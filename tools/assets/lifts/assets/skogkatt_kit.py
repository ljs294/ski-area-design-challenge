"""Shared drawing helpers for the Skogkatt groomer's builders (task 4.33, build 4): measured lines (mm) to faces.

Lines are lists of (a, b) points in mm as the spec gives them: side lines (x, z), plan lines (x, y). The asset frame is
the machine's: x forward (U), y to its right (V), z up (W); P() turns mm into the lift frame's metres.
"""
import math

from mathutils import Vector, geometry

from liftkit import prims
from liftkit.mesh import MeshBuilder

MM = 0.001
U, V, W = (1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0)


def P(q):
    return (q[0] * MM, q[1] * MM, q[2] * MM)


def interp(pairs, t):
    """Piecewise-linear value at t over (t, value) pairs sorted by t, held at the ends."""
    if t <= pairs[0][0]:
        return pairs[0][1]
    for (a, va), (b, vb) in zip(pairs, pairs[1:]):
        if t <= b:
            return va if b == a else va + (vb - va) * (t - a) / (b - a)
    return pairs[-1][1]


def by(pts, k):
    """A line's points as (coordinate k, the other coordinate), sorted by k."""
    return sorted((p[k], p[1 - k]) for p in pts)


def rdp(pts, tol):
    """Ramer-Douglas-Peucker thinning of an open line."""
    if len(pts) < 3:
        return list(pts)
    (ax, ay), (bx, by_) = pts[0], pts[-1]
    dx, dy = bx - ax, by_ - ay
    d = math.hypot(dx, dy) or 1e-9
    k, far = 0, -1.0
    for i in range(1, len(pts) - 1):
        e = abs((pts[i][0] - ax) * dy - (pts[i][1] - ay) * dx) / d
        if e > far:
            k, far = i, e
    if far <= tol:
        return [pts[0], pts[-1]]
    return rdp(pts[:k + 1], tol)[:-1] + rdp(pts[k:], tol)


def rdp_closed(pts, tol):
    pts = [tuple(p) for p in pts]
    if pts[0] == pts[-1]:
        pts = pts[:-1]
    k = max(range(len(pts)), key=lambda i: (pts[i][0] - pts[0][0]) ** 2 + (pts[i][1] - pts[0][1]) ** 2)
    return rdp(pts[:k + 1], tol)[:-1] + rdp(pts[k:] + pts[:1], tol)[:-1]


def near(pts, q):
    return min(range(len(pts)), key=lambda i: (pts[i][0] - q[0]) ** 2 + (pts[i][1] - q[1]) ** 2)


def run(pts, a, b):
    """A closed outline's points from the one nearest a on to the one nearest b, in the outline's own order."""
    i, j = near(pts, a), near(pts, b)
    return pts[i:j + 1] if i <= j else pts[i:] + pts[:j + 1]


def area2(poly):
    return sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1]))


def inside(p, poly):
    x, y = p
    hit = False
    for (x0, y0), (x1, y1) in zip(poly, poly[1:] + poly[:1]):
        if (y0 > y) != (y1 > y) and x < x0 + (x1 - x0) * (y - y0) / (y1 - y0):
            hit = not hit
    return hit


def turn(p, about, deg):
    """A 2D point turned about another, counter-clockwise in its plane."""
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    x, y = p[0] - about[0], p[1] - about[1]
    return (about[0] + x * c - y * s, about[1] + x * s + y * c)


def part(parts, name):
    """A moving part's own mesh, made on first use."""
    if name not in parts:
        parts[name] = MeshBuilder()
    return parts[name]


# ---------------------------------------------------------------------------------------------------------------
# paint by cuts: outlines drawn in a face's own plane, cut into it
def region(key, poly):
    """A painted area (key, outline, bounds), its outline counter-clockwise."""
    poly = [(float(a), float(b)) for a, b in poly]
    if area2(poly) < 0:
        poly.reverse()
    xs, zs = [p[0] for p in poly], [p[1] for p in poly]
    return (key, poly, (min(xs), min(zs), max(xs), max(zs)))


def classify(p, regs, key):
    for k, poly, _ in regs:
        if inside(p, poly):
            return k
    return key


def side_xz(q):
    return (q[0], q[2])


def cut(tri, regs, key, proj=side_xz):
    """One triangle cut along the regions' outlines in the plane proj maps it to: [(points, key)]."""
    a, b, c = [proj(q) for q in tri]
    if area2([a, b, c]) < 0:
        tri = [tri[0], tri[2], tri[1]]
        a, b, c = [proj(q) for q in tri]
    den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
    verts, polys = [a, b, c], [[0, 1, 2]]
    for _, poly, _ in regs:
        polys.append(list(range(len(verts), len(verts) + len(poly))))
        verts += poly
    vo, _, fo, _, _, of = geometry.delaunay_2d_cdt([Vector(v) for v in verts], [], polys, 0, 1e-3, True)
    out = []
    for fi, f in enumerate(fo):
        if 0 not in of[fi]:
            continue
        q = [(vo[i][0], vo[i][1]) for i in f]
        if abs(area2(q)) < 2.0:
            continue
        cen = (sum(p[0] for p in q) / len(q), sum(p[1] for p in q) / len(q))
        pts = []
        for p in q:
            l1 = ((b[1] - c[1]) * (p[0] - c[0]) + (c[0] - b[0]) * (p[1] - c[1])) / den
            l2 = ((c[1] - a[1]) * (p[0] - c[0]) + (a[0] - c[0]) * (p[1] - c[1])) / den
            l3 = 1.0 - l1 - l2
            pts.append(tuple(l1 * tri[0][i] + l2 * tri[1][i] + l3 * tri[2][i] for i in range(3)))
        out.append((pts, classify(cen, regs, key)))
    return out


def paint(faces, regs, cuts=True, proj=side_xz):
    """[(points, key, normal)]: each paintable face ({"pts", "key", "n", "paint"}) cut along the regions (cuts) or given
    its centre's colour."""
    out = []
    for f in faces:
        pts, key, n = f["pts"], f["key"], f["n"]
        if not f["paint"]:
            out.append((pts, key, n))
            continue
        if not cuts:
            c = [sum(v) / len(pts) for v in zip(*[proj(p) for p in pts])]
            out.append((pts, classify(c, regs, key), n))
            continue
        pieces, whole = [], True
        for i in range(1, len(pts) - 1):
            tri = [pts[0], pts[i], pts[i + 1]]
            flat = [proj(p) for p in tri]
            xs, zs = [p[0] for p in flat], [p[1] for p in flat]
            box = (min(xs), min(zs), max(xs), max(zs))
            hit = [r for r in regs if r[2][0] < box[2] and r[2][2] > box[0] and r[2][1] < box[3] and r[2][3] > box[1]]
            cen = (sum(xs) / 3.0, sum(zs) / 3.0)
            if not hit or abs(area2(flat)) < 300.0:   # nothing to cut, or edge-on in the drawing's plane
                pieces.append((tri, classify(cen, hit, key)))
                continue
            got = cut(tri, hit, key, proj)
            if len({k for _, k in got}) == 1:
                pieces.append((tri, got[0][1]))
            else:
                pieces += got
                whole = False
        if whole and len({k for _, k in pieces}) == 1:
            out.append((pts, pieces[0][1], n))
        else:
            out += [(p, k, n) for p, k in pieces]
    return out


def relief(pieces, levels, wall=None, grid=0.05):
    """Painted pieces given depth: each piece moves along the shell's smoothed normal by its key's level (mm, negative
    set back), and a wall is drawn wherever two pieces of different levels meet, so glazing sits back behind its frame
    and a panel stands proud of the one under it. wall(key_a, key_b) names a wall's key (default "trim"). Edges on the
    centreline (y = 0) get no wall: the other half is the mirror. Returns the pieces and the walls."""
    def k3(q):
        return (round(q[0] / grid), round(q[1] / grid), round(q[2] / grid))

    def unit(v):
        d = math.sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) or 1e-12
        return (v[0] / d, v[1] / d, v[2] / d)
    acc = {}
    for pts, key, n in pieces:
        m = newell3(list(pts))
        a = 0.5 * math.sqrt(m[0] * m[0] + m[1] * m[1] + m[2] * m[2])
        u = unit(n)
        for q in pts:
            v = acc.setdefault(k3(q), [0.0, 0.0, 0.0])
            for i in range(3):
                v[i] += u[i] * a
    norm = {k: unit((v[0], 0.0 if k[1] == 0 else v[1], v[2])) for k, v in acc.items()}

    def moved(q, lv):
        m = norm[k3(q)]
        return (q[0] + m[0] * lv, q[1] + m[1] * lv, q[2] + m[2] * lv) if lv else tuple(q)

    def lerp(a, b, t):
        return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
    out, edges = [], {}
    for pts, key, n in pieces:
        lv = levels.get(key, 0.0)
        out.append(([moved(q, lv) for q in pts], key, n))
        c = tuple(sum(q[i] for q in pts) / len(pts) for i in range(3))
        for a, b in zip(pts, list(pts[1:]) + list(pts[:1])):
            ka, kb = k3(a), k3(b)
            if ka == kb or (ka[1] == 0 and kb[1] == 0):
                continue
            e = (ka, kb) if ka < kb else (kb, ka)
            edges.setdefault(e, []).append((lv, key, a, b, c) if ka < kb else (lv, key, b, a, c))
    walls = []

    def put(hi, lo, ends):
        """A wall between the higher piece's edge and the lower piece's, facing the lower piece. ends: the two ends, each
        (point at the higher level, point at the lower level)."""
        (a1, a0), (b1, b0) = ends
        mid = lerp(a1, b1, 0.5)
        face = (lo[4][0] - mid[0], lo[4][1] - mid[1], lo[4][2] - mid[2])
        walls.append(([a1, b1, b0, a0], wall(hi[1], lo[1]) if wall else "trim", face))
    loose = []
    for e, hits in edges.items():
        if len(hits) == 1:
            loose.append(hits[0])
            continue
        hi, lo = max(hits, key=lambda h: h[0]), min(hits, key=lambda h: h[0])
        if hi[0] - lo[0] > 1e-6:
            put(hi, lo, [(moved(hi[2], hi[0]), moved(hi[2], lo[0])), (moved(hi[3], hi[0]), moved(hi[3], lo[0]))])
    # an edge one face cut and its neighbour did not: pair the pieces along the stretch they share
    for i, f in enumerate(loose):
        a, b = f[2], f[3]
        d = (b[0] - a[0], b[1] - a[1], b[2] - a[2])
        ln = math.sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2])
        if ln < 0.5:
            continue
        d = (d[0] / ln, d[1] / ln, d[2] / ln)
        for g in loose[i + 1:]:
            if abs(g[0] - f[0]) < 1e-6:
                continue
            ts = []
            for q in (g[2], g[3]):
                r = (q[0] - a[0], q[1] - a[1], q[2] - a[2])
                t = r[0] * d[0] + r[1] * d[1] + r[2] * d[2]
                off = math.sqrt(max(0.0, r[0] * r[0] + r[1] * r[1] + r[2] * r[2] - t * t))
                ts.append((t, off))
            if max(o for _, o in ts) > 0.2:
                continue
            (t0, _), (t1, _) = ts
            lo_t, hi_t = max(0.0, min(t0, t1)), min(ln, max(t0, t1))
            if hi_t - lo_t < 0.5 or abs(t1 - t0) < 1e-9:
                continue
            fa, fb = moved(f[2], f[0]), moved(f[3], f[0])
            ga, gb = moved(g[2], g[0]), moved(g[3], g[0])
            at_f = lambda t: lerp(fa, fb, t / ln)
            at_g = lambda t: lerp(ga, gb, (t - t0) / (t1 - t0))
            hi, lo, ph, pl = (f, g, at_f, at_g) if f[0] > g[0] else (g, f, at_g, at_f)
            put(hi, lo, [(ph(lo_t), pl(lo_t)), (ph(hi_t), pl(hi_t))])
    return out, walls


def emit(mb, pieces, st, side=1):
    for pts, key, n in pieces:
        if side < 0:
            pts, n = [(x, -y, z) for x, y, z in pts], (n[0], -n[1], n[2])
        mb.face(mb.verts_lift([P(p) for p in pts]), st[key], n)


# ---------------------------------------------------------------------------------------------------------------
# lettering: blocky stencil capitals and digits, as outlines to cut into a face
def glyph(ch, w=150.0, h=210.0, t=40.0, c=40.0):
    """A blocky character as (outline, holes), in (along the line, up)."""
    octa = [(c, 0), (w - c, 0), (w, c), (w, h - c), (w - c, h), (c, h), (0, h - c), (0, c)]

    def hole(lo, hi, k=None):
        k = 0.3 * t if k is None else k
        return [(t + k, lo), (w - t - k, lo), (w - t, lo + k), (w - t, hi - k), (w - t - k, hi), (t + k, hi), (t, hi - k), (t, lo + k)]
    m = 0.5 * h
    if ch in "0O":
        return octa, [hole(t, h - t)]
    if ch == "8":
        return octa, [hole(t, 0.5 * (h - t)), hole(0.5 * (h + t), h - t)]
    if ch == "T":
        return [(0, h), (w, h), (w, h - t), (0.5 * (w + t), h - t), (0.5 * (w + t), 0), (0.5 * (w - t), 0), (0.5 * (w - t), h - t), (0, h - t)], []
    if ch == "K":
        return [(0, 0), (t, 0), (t, 0.36 * h), (w - 1.25 * t, 0), (w, 0), (1.7 * t, 0.52 * h), (w, h), (w - 1.25 * t, h), (t, 0.66 * h), (t, h),
                (0, h)], []
    if ch == "S":
        return [(0, 0), (w, 0), (w, m + 0.5 * t), (t, m + 0.5 * t), (t, h - t), (w, h - t), (w, h), (0, h), (0, m - 0.5 * t), (w - t, m - 0.5 * t),
                (w - t, t), (0, t)], []
    if ch == "G":
        return [(0, 0), (w, 0), (w, m), (0.5 * w, m), (0.5 * w, m - t), (w - t, m - t), (w - t, t), (t, t), (t, h - t), (w, h - t), (w, h), (0, h)], []
    if ch == "A":
        return [(0, 0), (t, 0), (t, 0.3 * h), (w - t, 0.3 * h), (w - t, 0), (w, 0), (w, h - c), (w - c, h), (c, h), (0, h - c)], \
               [[(t, 0.3 * h + t), (w - t, 0.3 * h + t), (w - t, h - t), (t, h - t)]]
    raise ValueError(f"no glyph for {ch!r}")


def lettering(text, a, b, height, ink, ground, lean=0.0, gap=0.22):
    """Regions for text set along the line a -> b (its baseline, in the face's plane), letters `height` tall, read with
    a on the left: [(key, outline)] with each letter's holes (the ground's colour) ahead of its outline. The text is
    centred between a and b."""
    k = height / 210.0
    w, g = 150.0 * k, gap * 150.0 * k
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    e = ((b[0] - a[0]) / d, (b[1] - a[1]) / d)
    up = (-e[1], e[0])
    s0 = 0.5 * (d - (len(text) * w + (len(text) - 1) * g))
    regs = []
    for ch in text:
        outer, holes = glyph(ch, w, height, 40.0 * k, 40.0 * k)

        def put(q, s0=s0):
            s = s0 + q[0] + lean * q[1]
            return (a[0] + e[0] * s + up[0] * q[1], a[1] + e[1] * s + up[1] * q[1])
        regs += [(ground, [put(q) for q in hl]) for hl in holes]
        regs.append((ink, [put(q) for q in outer]))
        s0 += w + g
    return regs


# ---------------------------------------------------------------------------------------------------------------
# swept and flat solids
def sweep(mb, sections, styles, caps=(True, True), cap_style=None, closed=True):
    """A solid lofted through sections: each a list of the same number of (x, y, z) mm points round one outline, the
    stations ordered along the sweep. styles: one Style per outline edge (or one for all). Normals point away from the
    outline's inside whatever its winding and however concave it is."""
    n = len(sections[0])
    styles = styles if isinstance(styles, (list, tuple)) else [styles] * n
    axis = [sections[-1][0][i] - sections[0][0][i] for i in range(3)]
    for s0, s1 in zip(sections, sections[1:]):
        nrm = newell3(s0)
        flip = 1.0 if sum(nrm[i] * axis[i] for i in range(3)) > 0 else -1.0   # the outline's winding seen along the sweep
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            e = [s0[j][k] - s0[i][k] for k in range(3)]
            out = cross(e, nrm)
            out = [flip * v for v in out]
            if max(abs(v) for v in out) < 1e-9:
                continue
            q = [s0[i], s0[j], s1[j], s1[i]]
            if q[0] == q[3] and q[1] == q[2]:
                continue
            mb.face(mb.verts_lift([P(p) for p in dedupe(q)]), styles[i], tuple(out))
    cs = cap_style or styles[0]
    if caps[0]:
        mb.face(mb.verts_lift([P(p) for p in sections[0]]), cs.but(smooth=False, group=None), tuple(-v for v in axis))
    if caps[1]:
        mb.face(mb.verts_lift([P(p) for p in sections[-1]]), cs.but(smooth=False, group=None), tuple(axis))


def dedupe(q):
    out = []
    for p in q:
        if not out or max(abs(p[i] - out[-1][i]) for i in range(3)) > 1e-6:
            out.append(p)
    if len(out) > 1 and max(abs(out[0][i] - out[-1][i]) for i in range(3)) <= 1e-6:
        out.pop()
    return out


def newell3(pts):
    n = [0.0, 0.0, 0.0]
    for a, b in zip(pts, pts[1:] + pts[:1]):
        n[0] += (a[1] - b[1]) * (a[2] + b[2])
        n[1] += (a[2] - b[2]) * (a[0] + b[0])
        n[2] += (a[0] - b[0]) * (a[1] + b[1])
    return n


def cross(a, b):
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]


def slab_side(mb, poly, y0, y1, style, cap_style=None, caps=(True, True)):
    """A side-view outline [(x, z)] extruded across the machine from y0 to y1 (mm)."""
    lo, hi = min(y0, y1), max(y0, y1)
    prims.prism(mb, [(x * MM, z * MM) for x, z in poly], (0.0, lo * MM, 0.0), U, W, V, (hi - lo) * MM, cap_style or style, caps=caps,
                side_style=style)


def slab_plan(mb, poly, z0, z1, style, cap_style=None, caps=(True, True)):
    """A plan outline [(x, y)] extruded upward from z0 to z1 (mm)."""
    lo, hi = min(z0, z1), max(z0, z1)
    prims.prism(mb, [(x * MM, y * MM) for x, y in poly], (0.0, 0.0, lo * MM), U, V, W, (hi - lo) * MM, cap_style or style, caps=caps,
                side_style=style)


def box(mb, lo, hi, style, skip=()):
    prims.box(mb, P(lo), P(hi), style, skip=skip)


def rod(mb, a, b, r, sides, style, caps=(True, True)):
    prims.cylinder(mb, P(a), P(b), r * MM, sides, style, caps=caps)


def along(a, b, d):
    """The point d mm from a toward b."""
    ln = math.dist(a, b) or 1e-9
    return tuple(a[i] + (b[i] - a[i]) * d / ln for i in range(3))


def ram(barrel, rod_, fixed, moving, r, barrel_len, rod_len, st, sides=8):
    """A hydraulic ram at rest between two pins (mm): its barrel from the fixed pin toward the moving one, its rod from
    the moving pin back into the barrel. The two are separate parts, each aimed at the other's pin by the game, so the
    rod slides in the barrel as the pins move apart."""
    rod(barrel, along(fixed, moving, -r * 0.2), along(fixed, moving, barrel_len), r, sides, st["ram"])
    rod(barrel, along(fixed, moving, barrel_len - 30.0), along(fixed, moving, barrel_len + 12.0), r * 1.12, sides, st["ram"], caps=(True, True))
    rod(rod_, along(moving, fixed, -r * 0.2), along(moving, fixed, rod_len), r * 0.5, max(5, sides - 2), st["chrome"], caps=(True, False))
    rod(rod_, along(moving, fixed, -r * 0.9), along(moving, fixed, r * 0.9), r * 0.85, max(5, sides - 2), st["ram"])   # the rod's eye


def smooth(path, steps):
    """A smooth curve through the points (Catmull-Rom), `steps` pieces between each pair."""
    out = []
    n = len(path)
    for i in range(n - 1):
        p0, p1, p2, p3 = path[max(0, i - 1)], path[i], path[i + 1], path[min(n - 1, i + 2)]
        for j in range(steps):
            t = j / float(steps)
            out.append(tuple(0.5 * ((2.0 * p1[c]) + (-p0[c] + p2[c]) * t + (2.0 * p0[c] - 5.0 * p1[c] + 4.0 * p2[c] - p3[c]) * t * t
                                    + (-p0[c] + 3.0 * p1[c] - 3.0 * p2[c] + p3[c]) * t * t * t) for c in range(3)))
    out.append(tuple(path[-1]))
    return out


def zigzag(mb, a, b, teeth, depth, style, outward, down=(0.0, 0.0, -1.0)):
    """A saw edge: `teeth` triangles hanging `depth` mm below the line a -> b (mm)."""
    for k in range(teeth):
        p0 = tuple(a[i] + (b[i] - a[i]) * k / teeth for i in range(3))
        p1 = tuple(a[i] + (b[i] - a[i]) * (k + 1) / teeth for i in range(3))
        tip = tuple(0.5 * (p0[i] + p1[i]) + down[i] * depth for i in range(3))
        mb.face(mb.verts_lift([P(p0), P(p1), P(tip)]), style, outward)
