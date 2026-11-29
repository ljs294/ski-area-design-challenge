"""The patrol hut's close-up level (LOD0, within 20 m; owner 2026-11-27: more detail, only up close): the parts that
only it has, every number from patrolhut.json's `close` block. patrol_hut.build calls these when `close` is set; the
swaps inside its own builders (trim, sashes, roof ribs, balusters, risers, tower rods, the chimney's and propane's
extras) live there.

- siding(): modelled lap boards over the flat walls, gables and the pediment, each course a strip leaning out to
  `board.butt` at its bottom edge with the butt's face under it, cut round the casings, sills, drip caps, the vent
  and the lean-to's roof. The flat walls stay behind them (the footprint check reads those).
- deck_boards(): the deck's and porch's boards along u, `deckGap` apart, on the frame patrol_hut lowers under them.
- blankets(): two rolled blankets strapped on a toboggan's tarp.
- props(): the firewood stack, orange closure poles and a rope coil, a fence roll, the snow report board, the antenna
  cable.
Deterministic: no randomness; a log's shape comes from a fixed integer hash of its index.
"""
import math

from mathutils import Vector

from liftkit import prims

from . import patrol_hut as ph
from .shell import WallFrame

U, V, W = ph.U, ph.V, ph.W
m = ph.m
EPS = 1e-6


def _h(i, k):
    """A fixed pseudo-random fraction in [0, 1) from two integers (no state, the same every build)."""
    x = (i * 73856093) ^ (k * 19349663) ^ 0x5BD1E995
    x = (x * 2654435761) & 0xFFFFFFFF
    return ((x >> 8) % 10007) / 10007.0


# ---------------------------------------------------------------- siding
def _holes(g, key):
    """What the boards stop at on a wall: [(a0, a1, w0, w1)] in its frame (metres): each opening's casing, sill and drip
    cap, the gable vent's frame, and on +u the lean-to's roof where it meets the wall."""
    S = g.S
    T, C = S["trim"], S["close"]
    c, sn = m(T["casing"]), m(T["sillNose"])
    dh = m(C["dripCap"][0]) + 0.004
    out = []
    for o in S["openings"]:
        if o["wall"] != key:
            continue
        ac, hw = ph.wall_a(g, key, o["at"]), m(o["width"]) / 2
        a0, a1 = ac - hw, ac + hw
        if o["kind"] == "door":
            h = m(o["height"])
            out += [(a0 - c, a1 + c, -1.0, h + c), (a0 - c - 0.026, a1 + c + 0.026, h + c, h + c + dh)]
        elif o["kind"] == "vent":
            w0, w1 = m(o["sill"]), m(o["sill"] + o["height"])
            out.append((a0 - c, a1 + c, w0 - c, w1 + c))
        else:
            w0, w1 = m(o["sill"]), m(o["sill"] + o["height"])
            out += [(a0 - c - sn, a1 + c + sn, w0 - 0.045, w0), (a0 - c, a1 + c, w0, w1 + c),
                    (a0 - c - sn - 0.006, a1 + c + sn + 0.006, w1 + c, w1 + c + dh)]
    if key == "+u":
        lt = S["leanTo"]
        out.append((ph.wall_a(g, key, lt["v"][0] - lt["overhang"]), ph.wall_a(g, key, lt["v"][1] + lt["overhang"]),
                    m(lt["high"]) - 0.01, m(lt["high"] + lt["thick"]) + 0.01))
    return out


def _courses(mb, wf, length, bottom, plate, ridge, cb, holes, grid, ex, butt, style):
    """Lap courses on one wall frame from `bottom` up to the plate (ridge None) or on to the gable's apex at `ridge`:
    `cb` in from each end under the plate (the corner boards), the gable's sloped edges above it."""
    top = plate if ridge is None else ridge
    t0 = 0.003                      # a course's top edge, tucked under the next one's butt

    def lim(w):
        if ridge is None or w <= plate + EPS:
            return cb, length - cb
        half = (length / 2) * (ridge - w) / (ridge - plate)
        return length / 2 - half, length / 2 + half

    def n_at(w, c0):
        return butt + (t0 - butt) * (w - c0) / ex
    k = math.floor((bottom - grid) / ex + EPS)
    while grid + k * ex < top - EPS:
        c0, c1 = grid + k * ex, grid + (k + 1) * ex
        k += 1
        b0, b1 = max(c0, bottom), min(c1, top)
        if b1 - b0 < 0.004:
            continue
        bands = [(b0, plate), (plate, b1)] if ridge is not None and b0 < plate - EPS < b1 - 2 * EPS else [(b0, b1)]
        for p0, p1 in bands:
            here = [hl for hl in holes if hl[2] < p1 - EPS and hl[3] > p0 + EPS]
            cuts = sorted({x for hl in here for x in (hl[0], hl[1])})
            xs = [-1e9] + cuts + [1e9]
            for x0, x1 in zip(xs, xs[1:]):
                cover = [hl for hl in here if hl[0] <= x0 + EPS and hl[1] >= x1 - EPS]   # holes over this stretch
                pieces = [(p0, p1)]
                for hl in cover:   # the board's height minus what the trim covers
                    nxt = []
                    for q0, q1 in pieces:
                        if hl[3] <= q0 or hl[2] >= q1:
                            nxt.append((q0, q1))
                            continue
                        if hl[2] > q0:
                            nxt.append((q0, hl[2]))
                        if hl[3] < q1:
                            nxt.append((hl[3], q1))
                    pieces = nxt
                for q0, q1 in pieces:
                    if q1 - q0 < 0.004:
                        continue
                    _strip(mb, wf, x0, x1, q0, q1, c0, lim, n_at, style)


def _strip(mb, wf, x0, x1, q0, q1, c0, lim, n_at, style):
    """One piece of a course between a0 = x0 and x1 (clamped to the wall's edges at each height), q0..q1 up."""
    l0, r0 = max(x0, lim(q0)[0]), min(x1, lim(q0)[1])
    l1, r1 = max(x0, lim(q1)[0]), min(x1, lim(q1)[1])
    n0, n1 = n_at(q0, c0), n_at(q1, c0)
    out = Vector(wf.en)
    if r0 - l0 < 0.002 and r1 - l1 < 0.002:
        return
    if r1 - l1 < 0.002:      # the gable's apex: a triangle
        ph._q(mb, [wf.p(l0, q0, n0), wf.p(r0, q0, n0), wf.p((l1 + r1) / 2, q1, n1)], style, out)
    elif r0 - l0 < 0.002:
        ph._q(mb, [wf.p((l0 + r0) / 2, q0, n0), wf.p(r1, q1, n1), wf.p(l1, q1, n1)], style, out)
    else:
        ph._q(mb, [wf.p(l0, q0, n0), wf.p(r0, q0, n0), wf.p(r1, q1, n1), wf.p(l1, q1, n1)], style, out)
    if abs(q0 - c0) < EPS and r0 - l0 >= 0.002:   # the butt: the board's bottom edge, its shadow line
        ph._q(mb, [wf.p(l0, q0, 0.0), wf.p(r0, q0, 0.0), wf.p(r0, q0, n0), wf.p(l0, q0, n0)], style, -W)


def siding(mb, g, st):
    S = g.S
    ex, butt = m(S["siding"]["exposure"]), m(S["close"]["board"]["butt"])
    grid = m(S["wall"]["sidingBottom"])
    plate, ridge, cb = m(g.plate), m(g.ridgeU), m(S["trim"]["casing"])
    for key in ("+v", "-v", "+u", "-u"):
        wf, length = ph.wall_frame(g, key)
        bottom = 0.0 if key in ("+v", "-u") else grid   # under the deck and the porch floor no one sees them
        _courses(mb, wf, length, bottom, plate, ridge if key in ("+u", "-u") else None, cb, _holes(g, key),
                 grid, ex, butt, st["board"])
    hy = m(g.hv)   # the pediment over the porch beam: the entry gable's face
    wf = WallFrame((m(g.upf), -hy, 0.0), (0.0, 1.0, 0.0), (-1.0, 0.0, 0.0))
    _courses(mb, wf, 2 * hy, plate, plate, ridge, 0.0, [], grid, ex, butt, st["board"])


# ---------------------------------------------------------------- deck
def deck_boards(mb, g, st):
    """Boards along u on the deck (hv..vDeck, from the porch's front to the far wall's line) and the porch (-hv..hv),
    deck.boardWidth wide, `deckGap` apart, deck.board thick, their ends cut flush with the rims."""
    dk, gap = g.S["deck"], g.S["close"]["deckGap"]
    bw, th = dk["boardWidth"], dk["board"]
    for u0, u1, v0, v1, sty in ((g.upf, g.hu, g.hv, g.vDeck, st["deck_b"]), (g.upf, -g.hu, -g.hv, g.hv, st["porch_b"])):
        a = v0
        while a < v1 - 20:
            b = min(a + bw, v1)
            ph.bx(mb, u0, u1, a, b, -th, 0, sty, skip=("-2",))
            a = b + gap


# ---------------------------------------------------------------- toboggans
def blankets(mb, g, st, ua, ub, z_tarp, index):
    """Two rolled blankets across a toboggan's head end on its tarp, and a dark strap over each."""
    B = g.S["close"]["blankets"]
    tb = g.S["leanTo"]["toboggan"]
    r = m(B["dia"]) / 2
    z = m(z_tarp) + r
    for j, back in enumerate(B["from"]):
        vc = m(tb["v"][1] - back)
        sty = st["blanket"] if (j + index) % 2 == 0 else st["blanket_b"]
        prims.cylinder(mb, (m(ua + 80), vc, z), (m(ub - 80), vc, z), r, 8, sty, phase=0.2 * j)
        um = m((ua + ub) / 2) + (0.08 if j else -0.08)
        prims.cylinder(mb, (um - 0.02, vc, z), (um + 0.02, vc, z), r + 0.004, 8, st["strap"], caps=(False, False))


# ---------------------------------------------------------------- props
def props(mb, g, st):
    C = g.S["close"]
    _firewood(mb, g, st, C["firewood"])
    _bamboo(mb, g, st, C["bamboo"])
    _rope(mb, g, st, C["rope"])
    _fence(mb, g, st, C["fence"])
    _conditions(mb, g, st, C["conditions"])
    _cable(mb, g, st, C["cable"])


def _firewood(mb, g, st, F):
    """Split logs stacked against the entry wall (-u), ends out, on two sleepers: rows of five-sided pieces of varied
    size and turn, each row set over the gaps of the one below."""
    butt = m(g.S["close"]["board"]["butt"])
    back = -(m(g.hu) + butt + 0.01)              # the stack's back, just off the boards
    v0, v1 = m(F["v"][0]), m(F["v"][1])
    depth, height, r = m(F["depth"]), m(F["height"]), m(F["log"]) / 2
    sl = 0.07
    for vv in (v0 + 0.12, v1 - 0.12):   # the sleepers
        prims.box(mb, (back - depth, vv - 0.035, 0.0), (back, vv + 0.035, sl), st["bark"], skip=("-2",))
    pitch_v, pitch_z = 2 * r * 1.02, 2 * r * 0.9
    rows = int((height - sl) / pitch_z)
    i = 0
    for j in range(rows):
        zc = sl + r + j * pitch_z
        off = r if j % 2 else 0.0
        n = int((v1 - v0 - off) / pitch_v)
        for k in range(n):
            vc = v0 + off + r + k * pitch_v
            rad = [r * (0.80 + 0.2 * _h(i, q)) for q in range(5)]
            turn = 2 * math.pi * _h(i, 7)
            poly = [(vc + rad[q] * math.cos(turn + 2 * math.pi * q / 5), zc + rad[q] * math.sin(turn + 2 * math.pi * q / 5))
                    for q in range(5)]
            length = depth * (0.9 + 0.1 * _h(i, 9))
            prims.prism(mb, poly, (back, 0.0, 0.0), V, W, -U, length, st["log_end"], caps=(False, True),
                        side_style=st["bark"])
            i += 1


def _bamboo(mb, g, st, B):
    """Bamboo poles leaning on the hut's +u wall in the lean-to's mouth, fanned a little."""
    butt = m(g.S["close"]["board"]["butt"])
    wall = m(g.hu) + butt + 0.015
    gz = m(g.grade)
    L, r, foot = m(B["length"]), m(B["dia"]) / 2, m(B["foot"])
    n = B["count"]
    for i in range(n):
        vv = m(B["v"]) + (i - (n - 1) / 2) * 0.034
        f = Vector((wall + foot * (0.85 + 0.3 * _h(i, 1)), vv + 0.05 * (_h(i, 2) - 0.5), gz))
        rise = math.sqrt(max(L * L - (f.x - wall) ** 2, 0.1))
        top = Vector((wall, vv + 0.02 * (_h(i, 3) - 0.5), gz + rise))
        prims.cylinder(mb, tuple(f), tuple(top), r, 6, st["bamboo"], caps=(False, True))


def _rope(mb, g, st, R):
    """A coil of rope hung on the lean-to's end wall: a loop on a peg."""
    lt = g.S["leanTo"]
    face = m(g.uLT - lt["wall"]) - 0.02
    cv, cz, rr = m(R["v"]), m(g.grade + R["z"]), m(R["dia"]) / 2
    pts = [(face - 0.012 * (k % 2), cv + rr * math.cos(2 * math.pi * k / 10), cz + rr * math.sin(2 * math.pi * k / 10))
           for k in range(10)]
    prims.tube_path(mb, pts, 0.014, 4, st["rope"], caps=False, closed=True)
    prims.cylinder(mb, (face + 0.02, cv, cz + rr), (face - 0.04, cv, cz + rr), 0.01, 5, st["handle"], caps=(False, True))


def _fence(mb, g, st, F):
    """A roll of orange safety fence standing on end on grade: the roll's outside, its top showing the wound layers as
    two rings round a dark core."""
    c = Vector((m(F["u"]), m(F["v"]), m(g.grade)))
    r, h = m(F["dia"]) / 2, m(F["height"])
    prims.cylinder(mb, tuple(c), tuple(c + W * h), r, 12, st["fence"], caps=(False, True))
    prims.cylinder(mb, tuple(c + W * h), tuple(c + W * (h + 0.012)), r * 0.62, 10, st["fence"], caps=(False, True))
    prims.cylinder(mb, tuple(c + W * (h + 0.012)), tuple(c + W * (h + 0.02)), r * 0.22, 8, st["black"], caps=(False, True))

def _conditions(mb, g, st, B):
    """The snow report board on two posts by the foot of S1: a framed white face under a small red roof, a header
    band with white letters, and four rows each with a difficulty mark and an open (green) or closed (red) tab."""
    a = math.radians(B["facing"])
    n = Vector((math.cos(a), math.sin(a), 0.0))
    right = n.cross(W).normalized()
    base = Vector((m(B["u"]), m(B["v"]), 0.0))
    gz, deep = m(g.grade), m(g.deep)
    wd, hgt, bot, pw = m(B["width"]), m(B["height"]), m(g.grade + B["bottom"]), m(B["post"])
    top = bot + hgt
    for s in (-1, 1):   # posts, down to the posts' depth (the terrain clips them)
        c = base + right * s * (wd / 2 - pw / 2)
        prims.obox(mb, Vector((c.x, c.y, (deep + top + 0.12) / 2)), (right, n, W),
                   (pw / 2, pw / 2, (top + 0.12 - deep) / 2), st["post"], skip=("-2",))
    face = base + n * (pw / 2 + 0.012)
    prims.obox(mb, face + W * (bot + hgt / 2), (right, n, W), (wd / 2 + 0.03, 0.012, hgt / 2 + 0.03), st["post"])
    f = face + n * 0.013

    def Q(x0, x1, z0, z1, sty, d=0.0):
        pts = [f + n * d + right * x0 + W * z0, f + n * d + right * x1 + W * z0, f + n * d + right * x1 + W * z1,
               f + n * d + right * x0 + W * z1]
        ph._q(mb, pts, sty, n)
    Q(-wd / 2, wd / 2, bot, top, st["board_face"])
    hb = 0.13
    Q(-wd / 2, wd / 2, top - hb, top, st["sign"], 0.002)
    ph._letters(mb, B["text"], tuple(f + n * 0.004 + W * (top - hb / 2)), tuple(right), tuple(W), tuple(n),
                hb * 0.5, wd * 0.8, st["letters"])
    marks = [st["green"], st["ski_b"], st["black"], st["black"]]
    tabs = [st["green"], st["green"], st["ski"], st["green"]]
    row = (hgt - hb - 0.04) / 4
    for i in range(4):
        zc = top - hb - 0.02 - row * (i + 0.5)
        x = -wd / 2 + 0.09
        s = 0.035
        if i == 0:   # a circle
            ring = prims.ring_points(f + n * 0.003 + right * x + W * zc, n, s, 8)
            prims.fan(mb, ring, tuple(f + n * 0.003 + right * x + W * zc), marks[i], tuple(n))
        elif i == 1:   # a square
            Q(x - s, x + s, zc - s, zc + s, marks[i], 0.003)
        else:          # one or two diamonds
            for dx in ((0.0,) if i == 2 else (-0.03, 0.03)):
                c = f + n * 0.003 + right * (x + dx) + W * zc
                ph._q(mb, [c - W * s, c + right * s * 0.8, c + W * s, c - right * s * 0.8], marks[i], n)
        Q(-wd / 2 + 0.16, wd / 2 - 0.2, zc - 0.01, zc + 0.01, st["black"], 0.002)   # the trail's line of text
        Q(wd / 2 - 0.15, wd / 2 - 0.05, zc - 0.03, zc + 0.03, tabs[i], 0.003)
    ov = 0.08   # the little roof
    ridge = base + n * (pw / 2) + W * (top + 0.16)
    for s in (-1, 1):
        e = base + n * (pw / 2 + s * 0.2) + W * (top + 0.06)
        pts = [e - right * (wd / 2 + ov), e + right * (wd / 2 + ov), ridge + right * (wd / 2 + ov),
               ridge - right * (wd / 2 + ov)]
        ph._q(mb, pts, st["roof"], n * s + W)
        ph._q(mb, pts[::-1], st["roof"], -(n * s + W))


def _cable(mb, g, st, C):
    """The antenna cable from the tower's leg nearest the hut down to its back wall, with a little sag, into a gland."""
    t = g.S["tower"]
    s = m(t["face"])
    leg = Vector((m(t["u"]) + s / 2, m(t["v"]) + s / (2 * math.sqrt(3)), 0.0))
    butt = m(g.S["close"]["board"]["butt"])
    wall_v = -m(g.hv) - butt - 0.01
    p0 = Vector((leg.x, leg.y + 0.03, m(C["fromZ"])))
    p1 = Vector((leg.x, wall_v - 0.02, m(C["toZ"])))
    sag = m(C["sag"])
    pts = []
    for k in range(7):
        f = k / 6
        p = p0.lerp(p1, f)
        p.z -= sag * 4 * f * (1 - f)
        pts.append(tuple(p))
    prims.tube_path(mb, pts, 0.007, 4, st["black"], caps=False)
    prims.box(mb, (p1.x - 0.03, wall_v - 0.02, p1.z - 0.03), (p1.x + 0.03, wall_v + 0.01, p1.z + 0.03), st["steel"])
