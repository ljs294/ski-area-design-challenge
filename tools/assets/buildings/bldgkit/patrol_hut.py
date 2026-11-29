"""The ski patrol hut from its spec (patrolhut.json; task 4.50), every number through patrol_geom.Geom, the same
geometry the Gate 1 drawings are drawn from.

A long, low cabin with dark brown lap siding and a red ribbed-metal gable roof; the roof carried forward on two timber
posts as the entry porch, a closed pediment over its beam with the SKI PATROL board and the crossed-skis emblem; a
white nine-lite door between two windows; four windows along the view side over a raised deck the full length, with
a two-rail railing and stairs at both ends; a wood stove's chimney on the back slope and a propane cylinder for the
backup heater; a toboggan lean-to on the far gable, a weather mast, a lattice radio tower behind and an A-frame ski
rack at grade.
Working parts: a black lantern by the door, barn shades over the deck, two picnic tables, built-in benches, a door
mat, a shovel and a broom, mixed skis in the rack. The base art style (art-style-base.md, the pilot; owner 2026-11-27):
weathered colours, gear rather than decor (no curtains or mugs; orange closure poles and a fence roll), soft snow.

Posts, stair stringers, the skirt and the tower's foot run on down to `floor.postDepth`, so the terrain clips them at
the right height on a slope. LOD0 is the close-up level (within 20 m; owner 2026-11-27): LOD1's parts with modelled
lap boards, deck boards, balusters, trapezoid roof ribs, round tower bracing and the lived-in props of patrol_close.py.
LOD1 everything else; LOD2 no ribs, lettering, muntins or props, plain furniture; LOD3 a shell with the openings as
flat decals, slabs for the deck, stairs and railings, the tower's legs; LOD4 the walls, the roof, the deck and the
lean-to's roof. Inside the builders `lod` counts from LOD1 (0 there is LOD1) and `close` marks LOD0, so LOD1-4 are
the levels from before the close-up one, unchanged. Sockets: the door's sill, `label` (the SKI PATROL board), `chimney` (the cap,
for the steam wisp), each stair's foot at grade, `toboggans` (the lean-to's mouth), `tower_top`, and every light.
"""
import math

import bpy
from mathutils import Vector

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import GLASS, MeshBuilder, Style

from . import fixtures as fx
from .palette import LAMP, WINDOW
from .patrol_geom import Geom
from .shell import WallFrame, gable_infill, wall

LODS = 5
WALL = "siding_brown"
U, V, W = Vector((1.0, 0.0, 0.0)), Vector((0.0, 1.0, 0.0)), Vector((0.0, 0.0, 1.0))


def m(x):
    return x / 1000.0


def styles():
    return {
        "siding": Style("siding_brown"), "siding_ext": Style("siding_brown_ext"),
        "skirt": Style("skirt_brown"), "reveal": Style("trim_white"), "trim": Style("trim_white", snow=0.3),
        "sill": Style("trim_white", snow=0.8), "roof": Style("roof_red", snow=0.75), "rib": Style("roof_red", snow=0.6),
        "fascia": Style("fascia_brown"), "ceiling": Style("porch_ceiling"),
        "glass": Style("window_glass", livery=WINDOW, slot=GLASS),
        "door": Style("trim_white"), "knob": Style("machined"), "hinge": Style("louvre_dark"),
        "deck": Style("deck_weathered", snow=1.0), "porch": Style("deck_weathered", snow=0.25),
        "rim": Style("post_weathered"), "post": Style("post_weathered", snow=0.2), "rail": Style("post_weathered", snow=0.8),
        "tread": Style("deck_weathered", snow=1.0), "stringer": Style("post_weathered"),
        "sign": Style("sign_brown"), "letters": Style("trim_white"), "ski": Style("ski_red"),
        "badge": Style("ski_red"), "white": Style("trim_white"),
        "stove": Style("stove_black", snow=0.3), "flash": Style("galvanised", snow=0.6),
        "tank": Style("tank_white", snow=0.6), "steel": Style("galvanised", snow=0.2), "copper": Style("valve_maroon"),
        "lantern": Style("lantern_black", snow=0.3), "lens": Style("lamp_lens", livery=LAMP),
        "housing": Style("lantern_black", snow=0.3),
        "toboggan": Style("toboggan_orange"), "tarp": Style("tarp_navy", snow=0.5),
        "concrete": Style("concrete_base", snow=1.0), "table": Style("deck_weathered", snow=0.8),
        "mat": Style("rubber", snow=0.4), "blade": Style("safety_yellow"), "handle": Style("post_weathered"),
        "bristle": Style("paint_dark"), "ski_b": Style("sign_blue"),   # the snow report's blue square
        # the close-up level's: modelled boards carry no painted lap or plank lines (the geometry draws them)
        "board": Style("siding_brown_ext", trim="paint"), "deck_b": Style("deck_weathered", snow=1.0, trim="paint"),
        "porch_b": Style("deck_weathered", snow=0.25, trim="paint"), "log_end": Style("deck_weathered", snow=0.2),
        "bark": Style("post_weathered", snow=0.3), "bamboo": Style("safety_orange", snow=0.2),
        "fence": Style("safety_orange", snow=0.3), "rope": Style("toboggan_orange"),
        "blanket": Style("ski_red", snow=0.3), "blanket_b": Style("sign_blue", snow=0.3), "strap": Style("paint_dark"),
        "board_face": Style("trim_white"), "green": Style("transformer_green"), "black": Style("paint_dark"),
        "screen": Style("louvre_dark"), "kick": Style("machined"),
    }


def _q(mb, pts, style, outward):
    return mb.face(mb.verts_lift([tuple(p) for p in pts]), style, tuple(outward))


def bx(mb, u0, u1, v0, v1, z0, z1, style, skip=()):
    """An axis-aligned box from millimetres."""
    prims.box(mb, (m(min(u0, u1)), m(min(v0, v1)), m(min(z0, z1))), (m(max(u0, u1)), m(max(v0, v1)), m(max(z0, z1))),
              style, skip=skip)


def wall_frame(g, key):
    """A wall's frame at the floor: `a` along +u on the +-v walls (a = u + hu), along +v on the +-u walls (a = v + hv)."""
    hx, hy = m(g.hu), m(g.hv)
    if key in ("+v", "-v"):
        s = 1 if key == "+v" else -1
        return WallFrame((-hx, s * hy, 0.0), (1.0, 0.0, 0.0), (0.0, s, 0.0)), 2 * hx
    s = 1 if key == "+u" else -1
    return WallFrame((s * hx, -hy, 0.0), (0.0, 1.0, 0.0), (s, 0.0, 0.0)), 2 * hy


def wall_a(g, key, at):
    """A point's `a` along its wall, in metres, from the spec's `at` (mm)."""
    return m(at + (g.hu if key in ("+v", "-v") else g.hv))


def build(spec, lod, asset_id=None):
    g = Geom(spec)
    st = styles()
    a = Asset(asset_id or spec["catalog"]["id"])
    mb = MeshBuilder()
    a.lights, a.glow, a.problems = [], dict(spec["glow"]), []
    close = lod == 0        # the close-up level: LOD1's parts, some swapped for finer ones, and patrol_close's
    lod = max(0, lod - 1)   # from here on 0 is LOD1 (the level that was LOD0 before the close-up one), 3 is LOD4
    if lod >= 3:
        _far(mb, g, st)
    else:
        _walls(mb, g, st, lod, close)
        _roof(mb, g, st, lod, close)
        _porch_deck(mb, g, st, lod, close)
        _railings(mb, g, st, lod, close)
        for s_ in spec["stairs"]:
            _stair(mb, g, s_, st, lod, close)
        _lean_to(mb, g, st, lod, close)
        _chimney(mb, g, st, lod, close)
        _propane(mb, g, st, lod, close)
        _mast(mb, g, st, lod)
        _tower(mb, g, st, lod, close)
        _rack(mb, g, st, lod)
        _signs(mb, g, st, lod, close)
        _lights(mb, g, st, lod, a)
        if lod <= 1:
            _furniture(mb, g, st, lod)
        if lod == 0:
            _props(mb, g, st)
        if close:
            from . import patrol_close
            patrol_close.props(mb, g, st)
    a.body = mb
    _sockets(a, g)
    a.dims.update({"footprint": [g.L, g.Wd], "plate": g.plate, "ridge": round(g.ridgeU), "roofTop": round(g.ridgeT),
                   "eave": round(g.eaveT), "porch": spec["porch"]["depth"], "deck": spec["deck"]["depth"],
                   "grade": g.grade, "chimneyTop": spec["chimney"]["top"],
                   "windows": sum(o["kind"] == "doubleHung" for o in spec["openings"]), "lights": len(a.lights)})
    return a


# ---------------------------------------------------------------- the far box
def _far(mb, g, st):
    """LOD3: the walls and gables, the skirt, the roof's two slopes with their eave faces, the deck and porch as one
    slab, the lean-to's roof."""
    for key in ("+v", "-v", "+u", "-u"):
        wf, length = wall_frame(g, key)
        wall(mb, wf, length, [(m(g.S["wall"]["sidingBottom"]), m(g.plate), st["siding"])], [], st["reveal"])
        if key in ("+u", "-u"):
            gable_infill(mb, wf, length, m(g.plate), m(g.ridgeU), st["siding"])
    _roof_slabs(mb, g, st, ribs=False, boards=None)
    hx, hy = m(g.hu), m(g.hv)
    z0, zs = m(g.deckZ0), m(g.S["floor"]["skirt"]["top"])
    for s in (-1, 1):   # the skirt, front and back
        _q(mb, [(-hx, s * hy, z0), (hx, s * hy, z0), (hx, s * hy, zs), (-hx, s * hy, zs)], st["skirt"], (0, s, 0))
    upf, vd = m(g.upf), m(g.vDeck)
    _q(mb, [(upf, -hy, 0), (-hx, -hy, 0), (-hx, vd, 0), (upf, vd, 0)], st["deck"], W)
    _q(mb, [(-hx, hy, 0), (hx, hy, 0), (hx, vd, 0), (-hx, vd, 0)], st["deck"], W)
    _q(mb, [(upf, vd, z0), (hx, vd, z0), (hx, vd, 0), (upf, vd, 0)], st["rim"], V)
    _q(mb, [(upf, -hy, z0), (upf, vd, z0), (upf, vd, 0), (upf, -hy, 0)], st["rim"], -U)
    lt = g.S["leanTo"]
    rv0, rv1 = m(lt["v"][0] - lt["overhang"]), m(lt["v"][1] + lt["overhang"])
    zh, zl = m(lt["high"] + lt["thick"]), m(g.ltUnder(g.uLTR) + lt["thick"])
    _q(mb, [(hx, rv0, zh), (m(g.uLTR), rv0, zl), (m(g.uLTR), rv1, zl), (hx, rv1, zh)], st["roof"], W)


# ---------------------------------------------------------------- walls and openings
def _walls(mb, g, st, lod, close=False):
    S = g.S
    sb = m(S["wall"]["sidingBottom"])
    reveal = m(S["wall"]["thick"]) * 0.7
    butt = m(S["close"]["board"]["butt"]) if close else 0.0   # the boards' depth: trim stands that much prouder
    walls = {}
    for key in ("+v", "-v", "+u", "-u"):
        walls[key] = wall_frame(g, key) + ([],)
    for o in S["openings"]:
        if o["kind"] == "vent":
            continue   # in the gable, above the plate: a surface fixture
        a_ = wall_a(g, o["wall"], o["at"])
        w0 = 0.0 if o["kind"] == "door" else m(o["sill"])
        w1 = m(o["height"]) if o["kind"] == "door" else m(o["sill"] + o["height"])
        walls[o["wall"]][2].append((a_ - m(o["width"]) / 2, a_ + m(o["width"]) / 2, w0, w1))
    for key, (wf, length, openings) in walls.items():
        wall(mb, wf, length, [(sb, m(g.plate), st["siding"])], openings if lod <= 1 else [], st["reveal"], depth=reveal)
        if key in ("+u", "-u"):
            gable_infill(mb, wf, length, m(g.plate), m(g.ridgeU), st["siding"])
    for o in S["openings"]:
        wf = walls[o["wall"]][0]
        if o["kind"] == "doubleHung":
            _window(mb, g, wf, o, reveal * 0.6, st, lod, butt)
        elif o["kind"] == "door":
            _door(mb, g, wf, o, reveal * 0.6, st, lod, butt)
        else:
            _vent(mb, g, wf, o, st, lod)
    # the skirt boards round the crawl space, down to the posts' depth
    hx, hy = m(g.hu), m(g.hv)
    zd, zs = m(g.deep), m(S["floor"]["skirt"]["top"])
    for s in (-1, 1):
        _q(mb, [(-hx, s * hy, zd), (hx, s * hy, zd), (hx, s * hy, zs), (-hx, s * hy, zs)], st["skirt"], (0, s, 0))
        _q(mb, [(s * hx, -hy, zd), (s * hx, hy, zd), (s * hx, hy, zs), (s * hx, -hy, zs)], st["skirt"], (s, 0, 0))
    if close:   # modelled lap boards over the flat walls
        from . import patrol_close
        patrol_close.siding(mb, g, st)
    if lod <= 1:   # white corner boards
        cb, pr = m(S["trim"]["casing"]), m(S["trim"]["proud"]) + butt
        for su in (-1, 1):
            for sv in (-1, 1):
                u0, u1 = sorted((su * (hx + pr), su * (hx - cb)))
                v0, v1 = sorted((sv * (hy + pr), sv * (hy - cb)))
                prims.box(mb, (u0, v0, sb), (u1, v1, m(g.plate)), st["trim"],
                          skip=(("-0" if su > 0 else "+0"), ("-1" if sv > 0 else "+1")))


def _window(mb, g, wf, o, depth, st, lod, butt=0.0):
    """A white double-hung window: casing proud of the siding, a sill with a nose, two sashes and their meeting rail
    (LOD1); a flat glass decal at LOD3. The close-up level (butt > 0, the
    boards' depth): the casing and sill that much prouder, sash frames with depth and a drip cap over the head."""
    T = g.S["trim"]
    ac, hw = wall_a(g, o["wall"], o["at"]), m(o["width"]) / 2
    a0, a1, w0, w1 = ac - hw, ac + hw, m(o["sill"]), m(o["sill"] + o["height"])
    if lod >= 2:
        fx.panel(mb, wf, a0, a1, w0, w1, 0.012, st["glass"])
        return
    c, pr, sn = m(T["casing"]), m(T["proud"]) + butt, m(T["sillNose"])
    _casing(mb, wf, a0, a1, w0, w1, c, pr, st, lod)
    fx._wbox(mb, wf, a0 - c - sn, a1 + c + sn, w0 - 0.045, w0, 0.0, pr + 0.03, st["sill"])
    if butt:
        _drip_cap(mb, g, wf, a0 - c - sn, a1 + c + sn, w1 + c, pr, st)
    n = -depth
    fx.panel(mb, wf, a0, a1, w0, w1, n, st["glass"])
    if lod == 0:
        s = m(T["sash"])
        mid = (w0 + w1) / 2
        for b0, b1, c0, c1 in ((a0, a1, w1 - s, w1), (a0, a1, w0, w0 + s), (a0, a0 + s, w0 + s, w1 - s),
                               (a1 - s, a1, w0 + s, w1 - s)):   # the sash frames: flat, just proud of the glass
            if butt:   # with their depth
                fx._wbox(mb, wf, b0, b1, c0, c1, n, n + 0.032, st["trim"])
            else:
                fx.panel(mb, wf, b0, b1, c0, c1, n + 0.012, st["trim"])
        fx._wbox(mb, wf, a0 + s, a1 - s, mid - s * 0.6, mid + s * 0.6, n, n + 0.03 + butt, st["trim"])   # the meeting rail


def _drip_cap(mb, g, wf, a0, a1, w, pr, st):
    """The close-up level's drip cap over a head casing: a cap board on the head and its metal flashing's lip."""
    h, lip = (m(x) for x in g.S["close"]["dripCap"])
    fx._wbox(mb, wf, a0, a1, w, w + h, 0.0, pr + 0.012, st["trim"])
    fx._wbox(mb, wf, a0 - 0.006, a1 + 0.006, w + h, w + h + 0.004, 0.0, pr + 0.012 + lip, st["flash"])


def _casing(mb, wf, a0, a1, w0, w1, c, pr, st, lod):
    """The casing round an opening: boxes proud of the siding (LOD0), their faces only (LOD1)."""
    if lod == 0:
        fx.frame_trim(mb, wf, a0, a1, w0, w1, c, pr, st["trim"], sill=False)
        return
    for b0, b1, c0, c1 in ((a0 - c, a1 + c, w1, w1 + c), (a0 - c, a0, w0, w1), (a1, a1 + c, w0, w1)):
        fx.panel(mb, wf, b0, b1, c0, c1, pr, st["trim"])


def _door(mb, g, wf, o, depth, st, lod, butt=0.0):
    """The white nine-lite door: casing, the slab round its lite (3 x 3 panes behind muntins), two raised panels below,
    hinges on the `hinge` side and a knob on the latch side (LOD1); casing, slab, glass and knob (LOD2); decals (LOD3).
    The close-up level (butt > 0): the casing prouder, a drip cap, a kick plate and an oak threshold."""
    T = g.S["trim"]
    ac, hw, h = wall_a(g, o["wall"], o["at"]), m(o["width"]) / 2, m(o["height"])
    a0, a1 = ac - hw, ac + hw
    lw, lh = m(o["lite"][0]), m(o["lite"][1])
    l0, l1 = ac - lw / 2, ac + lw / 2
    s0, s1 = m(o["liteSill"]), m(o["liteSill"] + o["lite"][1])
    if lod >= 2:
        fx.panel(mb, wf, a0, a1, 0.0, h, 0.012, st["door"])
        fx.panel(mb, wf, l0, l1, s0, s1, 0.016, st["glass"])
        return
    c, pr = m(T["casing"]), m(T["proud"]) + butt
    _casing(mb, wf, a0, a1, 0.0, h, c, pr, st, lod)
    n = -depth
    if butt:
        _drip_cap(mb, g, wf, a0 - c - 0.02, a1 + c + 0.02, h + c, pr, st)
        fx.panel(mb, wf, a0 + 0.03, a1 - 0.03, 0.02, 0.135, n + 0.003, st["kick"])         # kick plate, under the panels
        fx._wbox(mb, wf, a0, a1, 0.0, 0.018, n, 0.045, st["porch"])                        # threshold
    for b0, b1, c0, c1 in ((a0, a1, 0.0, s0), (a0, a1, s1, h), (a0, l0, s0, s1), (l1, a1, s0, s1)):
        fx.panel(mb, wf, b0, b1, c0, c1, n, st["door"])
    gd = n - 0.03   # the glass, set back in the slab
    for (p0, p1, out) in (((l0, s0), (l1, s0), W), ((l0, s1), (l1, s1), -W)):
        _q(mb, [wf.p(p0[0], p0[1], n), wf.p(p1[0], p1[1], n), wf.p(p1[0], p1[1], gd), wf.p(p0[0], p0[1], gd)],
           st["door"], out)
    for b, out in ((l0, Vector(wf.ea)), (l1, -Vector(wf.ea))):
        _q(mb, [wf.p(b, s0, n), wf.p(b, s1, n), wf.p(b, s1, gd), wf.p(b, s0, gd)], st["door"], out)
    fx.panel(mb, wf, l0, l1, s0, s1, gd, st["glass"])
    latch = 1 if o["hinge"] == "-v" else -1   # the knob on the side away from the hinges (a runs along +v here)
    if o["wall"] in ("+v", "-v"):
        latch = 1 if o["hinge"] == "-u" else -1
    ka = ac + latch * (hw - 0.075)
    prims.cylinder(mb, wf.p(ka, 0.965, n), wf.p(ka, 0.965, n + 0.065), 0.028, 8 if lod == 0 else 6, st["knob"],
                   caps=(False, True))
    if lod != 0:
        return
    nx, ny = o["lites"]
    for i in range(1, nx):   # muntins
        x = l0 + lw * i / nx
        fx._wbox(mb, wf, x - 0.011, x + 0.011, s0, s1, gd, gd + 0.02, st["trim"])
    for j in range(1, ny):
        z = s0 + lh * j / ny
        fx._wbox(mb, wf, l0, l1, z - 0.011, z + 0.011, gd, gd + 0.02, st["trim"])
    for b0, b1 in ((l0, ac - 0.04), (ac + 0.04, l1)):   # two raised panels under the lite
        fx._wbox(mb, wf, b0, b1, 0.15, s0 - 0.15, n, n + 0.012, st["trim"])
    ha = ac - latch * hw
    for hz in (0.25, h / 2, h - 0.25):   # hinges
        fx._wbox(mb, wf, ha - 0.012 * latch - 0.01, ha - 0.012 * latch + 0.01, hz - 0.05, hz + 0.05, n, n + 0.012,
                 st["hinge"])


def _vent(mb, g, wf, o, st, lod):
    """The gable vent: a white casing and a dark louvred face, on the gable's siding."""
    c = m(g.S["trim"]["casing"])
    ac, hw = wall_a(g, o["wall"], o["at"]), m(o["width"]) / 2
    w0, w1 = m(o["sill"]), m(o["sill"] + o["height"])
    if lod >= 2:
        fx.panel(mb, wf, ac - hw - c, ac + hw + c, w0 - c, w1 + c, 0.012, st["trim"])
        return
    fx.frame_trim(mb, wf, ac - hw, ac + hw, w0, w1, c, 0.025, st["trim"], sill=True)
    fx.panel(mb, wf, ac - hw, ac + hw, w0, w1, 0.012, Style("louvre_dark"))
    if lod == 0:
        k = 5
        for i in range(k):
            z = w0 + (w1 - w0) * (i + 0.7) / k
            fx._wbox(mb, wf, ac - hw, ac + hw, z - 0.012, z + 0.012, 0.012, 0.03, st["trim"])


# ---------------------------------------------------------------- the roof
def _roof_slabs(mb, g, st, ribs, boards):
    """The two roof slopes from uR0 to uR1: tops, undersides (the porch's span as its ceiling), eave edges and rake
    ends. `boards`: the fascia boards proud of the eave edges; `ribs`: the ribbed panels' ribs, "trap" for the close-up
    level's (trapezoid major ribs, two small minor ribs a bay, a drip edge over the fascia)."""
    S = g.S
    u0, u1, hx = m(g.uR0), m(g.uR1), m(g.hu)
    ru, rt, ev, eu, et = m(g.ridgeU), m(g.ridgeT), m(g.eaveV), m(g.eaveU), m(g.eaveT)
    for s in (-1, 1):
        ve = s * ev
        up = Vector((0.0, s * g.t, 1.0)).normalized()
        _q(mb, [(u0, 0, rt), (u1, 0, rt), (u1, ve, et), (u0, ve, et)], st["roof"], up)
        if boards is not None:   # undersides: the porch ceiling over the porch, fascia brown over the eaves
            for a, b, sty in ((u0, -hx, st["ceiling"]), (-hx, u1, st["fascia"].but(snow=0.0))):
                _q(mb, [(a, 0, ru), (b, 0, ru), (b, ve, eu), (a, ve, eu)], sty, -up)
        _q(mb, [(u0, ve, eu), (u1, ve, eu), (u1, ve, et), (u0, ve, et)], st["fascia"], (0, s, 0))
        if boards is not None:
            for uu, e in ((u0, -1), (u1, 1)):   # rake ends
                _q(mb, [(uu, 0, ru), (uu, ve, eu), (uu, ve, et), (uu, 0, rt)], st["fascia"], (e, 0, 0))
        if boards:
            fa = m(S["roof"]["fascia"])
            v0, v1 = sorted((ve, ve + s * 0.025))
            prims.box(mb, (u0, v0, et - fa), (u1, v1, et), st["fascia"])
            if ribs == "trap":   # the drip edge: a metal lip over the fascia's top
                v0, v1 = sorted((ve + s * 0.025, ve + s * 0.033))
                prims.box(mb, (u0, v0, et - 0.045), (u1, v1, et + 0.004), st["flash"], skip=("-2",))
        if ribs == "trap":
            _trap_ribs(mb, g, st, s, up)
        elif ribs:
            pitch, half, hgt = m(S["roof"]["ribs"]), 0.02, 0.022
            n = int((u1 - u0 - 0.1) / pitch)
            off = (u1 - u0 - n * pitch) / 2
            vtop = s * 0.11
            for i in range(n + 1):
                u = u0 + off + i * pitch
                a0 = Vector((u - half, vtop, rt - 0.11 * g.t + 0.002))
                a1 = Vector((u + half, vtop, rt - 0.11 * g.t + 0.002))
                c_ = Vector((u, vtop, rt - 0.11 * g.t)) + up * hgt
                b0 = Vector((u - half, ve, et + 0.002))
                b1 = Vector((u + half, ve, et + 0.002))
                cb = Vector((u, ve, et)) + up * hgt
                _q(mb, [a0, b0, cb, c_], st["rib"], (-1, 0, 0))
                _q(mb, [c_, cb, b1, a1], st["rib"], (1, 0, 0))
                mb.face(mb.verts_lift([tuple(b0), tuple(b1), tuple(cb)]), st["rib"].but(snow=0.0), (0, s, 0))


def _trap_ribs(mb, g, st, s, up):
    """The close-up level's ribbed panels on one slope (s: -1 the back, +1 the view side): trapezoid major ribs at the
    rib pitch, from under the ridge cap to the eave, each closed at the eave; two low triangular minor ribs a bay."""
    S = g.S
    R = S["close"]["rib"]
    u0, u1 = m(g.uR0), m(g.uR1)
    rt, ev, et = m(g.ridgeT), m(g.eaveV), m(g.eaveT)
    pitch = m(S["roof"]["ribs"])
    bh, th, hg, mh = m(R["base"]) / 2, m(R["top"]) / 2, m(R["height"]), m(R["minor"])
    n = int((u1 - u0 - 0.1) / pitch)
    off = (u1 - u0 - n * pitch) / 2
    vtop, ve = s * 0.11, s * ev
    top_z, eave_z = rt - 0.11 * g.t, et
    rib = st["rib"]
    for i in range(n + 1):
        u = u0 + off + i * pitch
        a0, a1 = Vector((u - bh, vtop, top_z + 0.002)), Vector((u + bh, vtop, top_z + 0.002))
        b0, b1 = Vector((u - bh, ve, eave_z + 0.002)), Vector((u + bh, ve, eave_z + 0.002))
        at0, at1 = Vector((u - th, vtop, top_z)) + up * hg, Vector((u + th, vtop, top_z)) + up * hg
        bt0, bt1 = Vector((u - th, ve, eave_z)) + up * hg, Vector((u + th, ve, eave_z)) + up * hg
        _q(mb, [a0, b0, bt0, at0], rib, (-1, 0, s * 0.5))
        _q(mb, [at0, bt0, bt1, at1], rib, up)
        _q(mb, [at1, bt1, b1, a1], rib, (1, 0, s * 0.5))
        _q(mb, [b0, b1, bt1, bt0], rib.but(snow=0.0), (0, s, 0))   # its open end at the eave, closed
        if i == n:
            break
        for f in (1 / 3, 2 / 3):   # the minor ribs between this rib and the next
            um = u + pitch * f
            c0, c1 = Vector((um, vtop, top_z)) + up * mh, Vector((um, ve, eave_z)) + up * mh
            for sd in (-1, 1):
                p0 = Vector((um + sd * 0.008, vtop, top_z + 0.001))
                p1 = Vector((um + sd * 0.008, ve, eave_z + 0.001))
                _q(mb, [p0, p1, c1, c0] if sd < 0 else [c0, c1, p1, p0], rib, (sd, 0, s * 0.5))


def _roof(mb, g, st, lod, close=False):
    S = g.S
    _roof_slabs(mb, g, st, ribs="trap" if close else lod == 0, boards=lod <= 1)
    rc = S["roof"]["ridgeCap"]
    half = m(rc[0]) / 2
    base = m(g.ridgeT) - half * g.t
    prims.prism(mb, [(-half, base), (half, base), (0.0, m(g.ridgeT + rc[1]))], (m(g.uR0), 0.0, 0.0), V, W, U,
                m(g.uR1 - g.uR0), st[S["roof"].get("ridgeCapStyle", "rib")], caps=(True, True))   # a style key
    # the pediment over the porch beam: the gable closed with siding
    po = S["porch"]
    hy = m(g.hv)
    prims.prism(mb, [(-hy, m(g.plate)), (hy, m(g.plate)), (0.0, m(g.ridgeU))], (m(g.upf), 0.0, 0.0), V, W, U,
                m(po["pediment"]), st["siding_ext"], caps=(True, False))


# ---------------------------------------------------------------- porch, deck, posts
def _porch_deck(mb, g, st, lod, close=False):
    S = g.S
    po, dk = S["porch"], S["deck"]
    hx, hy = g.hu, g.hv
    z0 = g.deckZ0
    # porch floor and deck (one L), their rims and undersides; at the close-up level the frame stops under the
    # boards, which patrol_close lays on it
    zt = -dk["board"] if close else 0
    top = ("+2",) if close else ()
    bx(mb, g.upf, -hx, -hy, hy, z0, zt, st["porch"], skip=("+0", "+1") + top + (() if lod <= 1 else ("-2",)))
    bx(mb, g.upf, hx, hy, g.vDeck, z0, zt, st["deck"], skip=("-1",) + top + (() if lod <= 1 else ("-2",)))
    _restyle_last_sides(mb, st)
    if close:
        from . import patrol_close
        patrol_close.deck_boards(mb, g, st)
    # porch posts and beam
    bw, bd = po["beam"]
    q = po["post"] / 2
    for pp in po["posts"]:
        bx(mb, g.upf, g.upf + po["post"], pp["v"] - q, pp["v"] + q, g.deep, g.plate - bd, st["post"], skip=("-2",))
    bv = max(abs(pp["v"]) for pp in po["posts"]) + q
    bx(mb, g.upf, g.upf + bw, -bv, bv, g.plate - bd, g.plate, st["post"])
    q = S["floor"]["post"] / 2
    for u, v in dk["posts"]:
        bx(mb, u - q, u + q, v - q, v + q, g.deep, z0, st["post"], skip=("-2", "+2"))


def _restyle_last_sides(mb, st):
    """The deck's and porch's boxes: their vertical faces are the rim joists, not the boards."""
    for fi in range(len(mb.faces) - 12, len(mb.faces)):
        if fi < 0:
            continue
        pts = [mb.verts[i] for i in mb.faces[fi]]
        zs = [p.z for p in pts]
        if max(zs) - min(zs) > 0.01 and mb.style[fi].cls == "timber_deck":
            mb.style[fi] = st["rim"]


def _railings(mb, g, st, lod, close=False):
    """Posts and two rails (cap and mid rail); the close-up level adds a bottom rail and 2x2 balusters between the
    posts at about `close.baluster.spacing` centres (4 in clear)."""
    R = g.S["railing"]
    ph = R["post"] / 2
    for run in g.railRuns:
        ax, c, a0, a1 = run
        posts = g.rail_posts(run)
        posts = posts if lod == 0 else posts[::2] + ([posts[-1]] if len(posts) % 2 == 0 else []) if lod == 1 else [a0, a1]
        for p in posts:
            if ax == "u":
                bx(mb, p - ph, p + ph, c - ph, c + ph, 0, R["height"] - R["cap"][1], st["post"], skip=("-2", "+2"))
            else:
                bx(mb, c - ph, c + ph, p - ph, p + ph, 0, R["height"] - R["cap"][1], st["post"], skip=("-2", "+2"))
        rails = [(R["cap"], R["height"])] + ([(R["midRail"], R["midAt"])] if lod <= 1 else [])
        if close:
            B = g.S["close"]["baluster"]
            rails.append((B["bottomRail"], B["bottomAt"]))
            q = B["size"] / 2
            for p0, p1 in zip(posts, posts[1:]):
                s0, s1 = p0 + ph, p1 - ph
                n = int((s1 - s0) // B["spacing"])
                for k in range(n):
                    x = s0 + (s1 - s0) * (k + 0.5) / n
                    lo, hi = B["bottomAt"], R["height"] - R["cap"][1]
                    if ax == "u":
                        bx(mb, x - q, x + q, c - q, c + q, lo, hi, st["post"], skip=("-2", "+2"))
                    else:
                        bx(mb, c - q, c + q, x - q, x + q, lo, hi, st["post"], skip=("-2", "+2"))
        for (w_, h_), z in rails:
            if ax == "u":
                bx(mb, a0 - ph, a1 + ph, c - w_ / 2, c + w_ / 2, z - h_, z, st["rail"])
            else:
                bx(mb, c - w_ / 2, c + w_ / 2, a0 - ph, a1 + ph, z - h_, z, st["rail"])


def _stair(mb, g, s_, st, lod, close=False):
    """Treads on two stringers, the pitch kept on down to the posts' depth (the terrain clips it); the close-up level
    closes each step with a riser set back under the tread above (its nosing)."""
    u0, d, r, tr, n_vis, n_all = g.stair(s_)
    v0, v1 = s_["at"] - s_["width"] / 2, s_["at"] + s_["width"] / 2
    ue = u0 + d * n_all * tr
    if lod >= 2:
        p0 = Vector((m(u0), m(s_["at"]), m(-r - 90)))
        p1 = Vector((m(ue), m(s_["at"]), m(-r * (n_all + 1) - 90)))
        prims.beam(mb, p0, p1, m(s_["width"]), 0.18, st["tread"])
        return
    for i in range(1, (n_all if lod == 0 else min(n_all, n_vis + 4)) + 1):
        a_, b_ = u0 + d * (i - 1) * tr, u0 + d * i * tr
        z = -i * r
        bx(mb, a_, b_, v0 + 38, v1 - 38, z - 38, z, st["tread"], skip=("-2",))
        if close and i > 1:   # the riser under the tread above's front edge, set back by the nosing
            ur = m(a_ - d * g.S["close"]["riserNose"])
            _q(mb, [(ur, m(v0 + 38), m(z - 38)), (ur, m(v1 - 38), m(z - 38)), (ur, m(v1 - 38), m(z + r - 38)),
                    (ur, m(v0 + 38), m(z + r - 38))], st["stringer"], (d, 0, 0))
    for vs in ((v0, v0 + 38), (v1 - 38, v1)):
        top0, top1 = -r - 38, -r * (1 + n_all) - 38
        poly = [(m(u0), m(top0)), (m(u0), m(top0 - s_["stringer"])), (m(ue), m(top1 - s_["stringer"])), (m(ue), m(top1))]
        prims.prism(mb, poly, (0.0, m(vs[0]), 0.0), U, W, V, m(vs[1] - vs[0]), st["stringer"])


# ---------------------------------------------------------------- lean-to, chimney, propane, mast, tower, rack
def _lean_to(mb, g, st, lod, close=False):
    S = g.S
    lt = S["leanTo"]
    v0, v1 = lt["v"]
    hx = g.hu
    base = g.grade - 300
    prims.prism(mb, [(m(hx), m(base)), (m(g.uLT), m(base)), (m(g.uLT), m(lt["low"])), (m(hx), m(lt["high"]))],
                (0.0, m(v0), 0.0), U, W, V, m(lt["wall"]), st["siding_ext"])
    bx(mb, g.uLT - lt["wall"], g.uLT, v0 + lt["wall"], v1 - lt["post"], base, lt["low"], st["siding_ext"], skip=("-2",))
    bx(mb, g.uLT - lt["post"], g.uLT, v1 - lt["post"], v1, g.deep, lt["low"], st["post"], skip=("-2",))
    rv0, rv1 = v0 - lt["overhang"], v1 + lt["overhang"]
    th = lt["thick"]
    poly = [(m(hx), m(lt["high"])), (m(g.uLTR), m(g.ltUnder(g.uLTR))), (m(g.uLTR), m(g.ltUnder(g.uLTR) + th)),
            (m(hx), m(lt["high"] + th))]
    prims.prism(mb, poly, (0.0, m(rv0), 0.0), U, W, V, m(rv1 - rv0), st["roof"], side_style=None)
    if lod == 0:   # the lean-to roof's ribs, down its slope
        slope = Vector((m(g.uLTR - hx), 0.0, m(g.ltUnder(g.uLTR) - lt["high"])))
        up = Vector((-slope.z, 0.0, slope.x)).normalized()
        pitch = m(S["roof"]["ribs"])
        n = int(m(rv1 - rv0) / pitch)
        off = (m(rv1 - rv0) - (n - 1) * pitch) / 2
        for i in range(n):
            v = m(rv0) + off + i * pitch
            a0 = Vector((m(hx), v - 0.02, m(lt["high"] + th) + 0.002))
            a1 = Vector((m(hx), v + 0.02, m(lt["high"] + th) + 0.002))
            c_ = Vector((m(hx), v, m(lt["high"] + th))) + up * 0.022
            b0, b1, cb = a0 + slope, a1 + slope, c_ + slope
            _q(mb, [a0, b0, cb, c_], st["rib"], (0, -1, 0))
            _q(mb, [c_, cb, b1, a1], st["rib"], (0, 1, 0))
    if lod <= 1:   # the rescue toboggans: fibreglass tubs with their covers, on the ground
        tb = lt["toboggan"]
        for tg in lt["toboggans"]:
            ua, ub = tg["u"]
            z0, z1 = g.grade + 20, g.grade + tb["height"]
            sec = [(m(ua), m(z1)), (m(ua + 70), m(z0)), (m(ub - 70), m(z0)), (m(ub), m(z1))]
            prims.prism(mb, sec, (0.0, m(tb["v"][0]), 0.0), U, W, V, m(tb["v"][1] - tb["v"][0]), st["toboggan"])
            _q(mb, [(m(ua + 25), m(tb["v"][0] + 30), m(z1 + 4)), (m(ub - 25), m(tb["v"][0] + 30), m(z1 + 4)),
                    (m(ub - 25), m(tb["v"][1] - 30), m(z1 + 4)), (m(ua + 25), m(tb["v"][1] - 30), m(z1 + 4))], st["tarp"], W)
            if close:   # two rolled blankets on the tarp at the head end, and the straps holding them
                from . import patrol_close
                patrol_close.blankets(mb, g, st, ua, ub, z1 + 4, lt["toboggans"].index(tg))


def _chimney(mb, g, st, lod, close=False):
    """A wood-stove style chimney: a flashing boot on the slope, the pipe, a storm collar, a peaked rain cap on legs and
    a brace to the roof toward the ridge; the close-up level adds the spark screen under the cap and a band with two
    straps down to the roof along the slope."""
    ch = g.S["chimney"]
    u, v, r = m(ch["u"]), m(ch["v"]), m(ch["dia"]) / 2
    top = m(ch["top"])
    low = m(g.top(abs(ch["v"]) + ch["dia"] / 2))
    sides = 8 if lod <= 1 else 6
    prims.cylinder(mb, (u, v, low - 0.06), (u, v, top), r, sides, st["stove"], caps=(False, lod > 0))
    if lod >= 2:
        prims.cylinder(mb, (u, v, top + m(ch["capGap"])), (u, v, top + m(ch["cap"][1])), m(ch["cap"][0]) / 2, 6,
                       st["stove"], r1=0.01, caps=(True, False))
        return
    # flashing boot: a plate on the slope and its cone
    b = m(ch["boot"]) / 2
    sgn = 1 if ch["v"] > 0 else -1
    pts = []
    for du, dv in ((-b, -b), (b, -b), (b, b), (-b, b)):
        vv = v + dv
        pts.append((u + du, vv, m(g.top(abs(vv * 1000))) + 0.006))
    _q(mb, pts, st["flash"], (0, sgn * g.t, 1))
    hi = m(g.top(abs(ch["v"]) - ch["dia"] / 2))
    prims.cylinder(mb, (u, v, low - 0.02), (u, v, hi + 0.10), r + 0.06, sides, st["flash"], r1=r + 0.012, caps=(False, False))
    cw, chh = m(ch["collar"][0]) / 2, m(ch["collar"][1])
    prims.cylinder(mb, (u, v, hi + 0.10), (u, v, hi + 0.10 + chh), cw, sides, st["stove"], r1=r + 0.006, caps=(True, False))
    gap, cr, cht = m(ch["capGap"]), m(ch["cap"][0]) / 2, m(ch["cap"][1])
    prims.cylinder(mb, (u, v, top + gap), (u, v, top + cht), cr, sides, st["stove"], r1=0.012, caps=(True, False))
    if lod == 0:
        for k in range(3):   # the cap's legs
            ang = 2 * math.pi * k / 3 + 0.3
            p = (u + math.cos(ang) * (r - 0.01), v + math.sin(ang) * (r - 0.01))
            prims.box(mb, (p[0] - 0.006, p[1] - 0.006, top), (p[0] + 0.006, p[1] + 0.006, top + gap + 0.01), st["stove"])
        br = ch["brace"]
        zb, vb = m(br["at"]), m(br["toV"])
        for du in (-0.28, 0.28):   # two rods to the roof, toward the ridge
            foot = Vector((u + du, vb, m(g.top(abs(br["toV"]))) + 0.01))
            prims.cylinder(mb, (u, v, zb), tuple(foot), 0.008, 5, st["stove"], caps=(False, False))
        prims.cylinder(mb, (u, v, zb - 0.02), (u, v, zb + 0.02), r + 0.012, sides, st["stove"], caps=(False, False))
    if close:
        prims.cylinder(mb, (u, v, top), (u, v, top + gap), r + 0.004, sides, st["screen"], caps=(False, False))
        zs_ = hi + 0.55   # the strap band, and a strap each way along the ridge to the roof
        prims.cylinder(mb, (u, v, zs_ - 0.015), (u, v, zs_ + 0.015), r + 0.01, sides, st["flash"], caps=(False, False))
        roof_z = m(g.top(abs(ch["v"]))) + 0.004
        for du in (-1, 1):
            prims.beam(mb, Vector((u + du * (r + 0.005), v, zs_)), Vector((u + du * 0.5, v, roof_z)), 0.025, 0.004,
                       st["flash"], up=V)


def _propane(mb, g, st, lod, close=False):
    """The propane cylinder on the back wall (it feeds the backup wall heater): foot ring, body, dome, the collar round the valve;
    the pigtail up to the regulator on the wall and the line into the wall (LOD1); a paver under it. The close-up
    level adds the valve's handwheel, the regulator's bell and vent and two clips holding the line to the wall."""
    ps = g.S["propaneSize"]
    r, hgt = m(ps["dia"]) / 2, m(ps["height"])
    gz = m(g.grade)
    for lp in g.S["propane"]:
        u, v = m(lp["u"]), m(lp["v"])
        if lod <= 1:
            prims.box(mb, (u - 0.22, v - 0.22, gz - 0.06), (u + 0.22, v + 0.22, gz), st["concrete"], skip=("-2",))
        if lod >= 2:
            prims.cylinder(mb, (u, v, gz), (u, v, gz + hgt), r, 6, st["tank"], caps=(False, True))
            continue
        k = hgt / 0.762
        prof = [(r * 0.93, 0.0), (r, 0.05 * k), (r, 0.56 * k), (r * 0.85, 0.635 * k), (r * 0.45, 0.665 * k), (0.0, 0.67 * k)]
        prims.lathe(mb, (u, v, gz), W, prof, 10 if lod == 0 else 8, st["tank"], closed=False)
        prims.cylinder(mb, (u, v, gz + 0.60 * k), (u, v, gz + hgt), r * 0.66, 8, st["tank"],
                       caps=(False, False))
        if lod == 0:
            prims.box(mb, (u - 0.02, v - 0.02, gz + 0.67 * k), (u + 0.02, v + 0.02, gz + 0.72 * k), st["steel"])
            wall_v = -m(g.hv) if lp["v"] < 0 else m(g.hv)
            sgn = 1 if lp["v"] < 0 else -1
            reg = Vector((u + 0.18, wall_v - sgn * 0.045, gz + 1.05))
            prims.box(mb, (reg.x - 0.05, reg.y - 0.035, reg.z - 0.05), (reg.x + 0.05, reg.y + 0.035, reg.z + 0.05),
                      st["steel"])
            prims.tube_path(mb, [(u, v, gz + 0.72 * k), (u + 0.06, v, gz + 0.86), (reg.x, reg.y, reg.z - 0.06)], 0.006, 5,
                            st["copper"])
            prims.cylinder(mb, (reg.x, reg.y, reg.z + 0.05), (reg.x, reg.y, reg.z + 0.16), 0.008, 5, st["copper"],
                           caps=(False, False))
            prims.cylinder(mb, (reg.x, reg.y, reg.z + 0.16), (reg.x, wall_v, reg.z + 0.16), 0.008, 5, st["copper"],
                           caps=(False, False))
            if close:
                vz = gz + 0.72 * k
                prims.cylinder(mb, (u, v, vz), (u, v, vz + 0.014), 0.034, 8, st["housing"])        # the handwheel
                prims.cylinder(mb, (u, v, vz + 0.014), (u, v, vz + 0.03), 0.008, 5, st["steel"], caps=(False, True))
                out = -sgn * 0.035   # the regulator's bell on its front, and its vent below
                prims.cylinder(mb, (reg.x, reg.y + out, reg.z), (reg.x, reg.y + out * 1.9, reg.z), 0.05, 8, st["steel"],
                               r1=0.032, caps=(False, True))
                prims.cylinder(mb, (reg.x, reg.y, reg.z - 0.05), (reg.x, reg.y, reg.z - 0.075), 0.012, 6, st["housing"],
                               caps=(False, True))
                y0, y1 = sorted((wall_v - sgn * 0.056, wall_v))   # a clip round the riser, to the wall
                prims.box(mb, (reg.x - 0.012, y0, reg.z + 0.09), (reg.x + 0.012, y1, reg.z + 0.11), st["steel"])


def _mast(mb, g, st, lod):
    ms = g.S["mast"]
    u, v, r = m(ms["u"]), m(ms["v"]), m(ms["dia"]) / 2
    top = m(ms["top"])
    prims.cylinder(mb, (u, v, m(ms["from"])), (u, v, top), r, 6 if lod == 0 else 4, st["steel"], caps=(True, True))
    if lod >= 2:
        return
    hx = m(g.hu)
    for z in ms["brackets"]:
        prims.beam(mb, Vector((hx, v, m(z))), Vector((u, v, m(z))), 0.04, 0.04, st["steel"])
    prims.cylinder(mb, (u - 0.38, v, top - 0.08), (u + 0.38, v, top - 0.08), 0.012, 6, st["steel"])
    if lod == 0:
        for sx in (-0.38, 0.38):   # the anemometer's cups and the vane
            prims.cylinder(mb, (u + sx, v, top - 0.08), (u + sx, v, top + 0.0), 0.05, 6, st["white"])
        prims.box(mb, (u, v - 0.004, top + 0.04), (u + 0.28, v + 0.004, top + 0.12), st["housing"])


def _tower(mb, g, st, lod, close=False):
    """A three-legged lattice radio tower on a concrete base: legs, horizontals and alternating diagonals on each face as
    flat two-sided strips, a whip and a cross-arm at the top (LOD1); legs and one-sided diagonals (LOD2); the legs (LOD3).
    The bracing is 15 mm rod: a strip reads the same as a round member from a few metres off, at a quarter the cost;
    the close-up level draws it round (four smooth sides)."""
    t = g.S["tower"]
    cu, cv = m(t["u"]), m(t["v"])
    s = m(t["face"])
    z0, z1 = m(g.grade), m(g.grade + t["height"])
    legs = [Vector((cu - s / 2, cv + s / (2 * math.sqrt(3)), 0)), Vector((cu + s / 2, cv + s / (2 * math.sqrt(3)), 0)),
            Vector((cu, cv - s / math.sqrt(3), 0))]
    for p in legs:
        prims.cylinder(mb, (p.x, p.y, m(g.deep)), (p.x, p.y, z1), m(t["leg"]) / 2, 6 if lod == 0 else 4, st["steel"],
                       caps=(False, True))
    if lod <= 1:
        prims.box(mb, (cu - 0.45, cv - 0.45, z0 - 0.3), (cu + 0.45, cv + 0.45, z0 + 0.08), st["concrete"], skip=("-2",))
    if lod >= 2:
        return
    bay = m(t["bay"])
    n = int((z1 - z0) / bay + 1e-6)
    rr = 0.007
    for f in range(3):
        a, b = legs[f], legs[(f + 1) % 3]
        for i in range(n):
            za, zb = z0 + i * bay, z0 + (i + 1) * bay
            p0, p1 = (a, b) if i % 2 == 0 else (b, a)
            out = ((a + b) / 2 - Vector((cu, cv, 0))).normalized()
            along = (b - a).normalized() * 0.012
            q0, q1 = Vector((p0.x, p0.y, za)), Vector((p1.x, p1.y, zb))
            if close:   # round rod: the diagonal and the bay's top horizontal
                prims.cylinder(mb, tuple(q0), tuple(q1), rr, 4, st["steel"], caps=(False, False), smooth=True)
                prims.cylinder(mb, (a.x, a.y, zb), (b.x, b.y, zb), rr, 4, st["steel"], caps=(False, False), smooth=True)
                continue
            strips = [([q0 - along, q0 + along, q1 + along, q1 - along], 1)]   # the diagonal, in its face's plane
            if lod == 0:   # the horizontal at the bay's top: a strip standing in the face's plane
                h0, h1 = Vector((a.x, a.y, zb)), Vector((b.x, b.y, zb))
                strips.append(([h0 - W * rr * 1.6, h1 - W * rr * 1.6, h1 + W * rr * 1.6, h0 + W * rr * 1.6], 1))
            for k, (pts, _) in enumerate(strips):
                _q(mb, pts, st["steel"], out)
                if lod == 0 and k == 0:   # the diagonals' inner side, so the far faces' zigzag shows through the tower
                    _q(mb, pts[::-1], st["steel"], -out)
    if lod == 0:
        prims.cylinder(mb, (cu, cv, z1), (cu, cv, z1 + m(t["whip"])), 0.012, 6, st["steel"], r1=0.006)
        prims.cylinder(mb, (cu - 0.25, cv, z1 - 0.3), (cu + 0.25, cv, z1 - 0.3), 0.015, 6, st["steel"])


def _rack(mb, g, st, lod):
    rk = g.S["rack"]
    u0, u1 = m(rk["u"][0]), m(rk["u"][1])
    v, b, h = m(rk["v"]), m(rk["base"]) / 2, m(rk["height"])
    z0 = m(g.grade)
    for u in (u0, u1):
        for s in (-1, 1):
            prims.beam(mb, Vector((u, v + s * b, z0)), Vector((u, v + s * 0.02, z0 + h)), 0.045, 0.089, st["post"], up=V)
    prims.beam(mb, Vector((u0, v, z0 + h - 0.04)), Vector((u1, v, z0 + h - 0.04)), 0.089, 0.045, st["post"])
    if lod >= 2:
        return
    lowz = 0.38
    for s in (-1, 1):
        prims.beam(mb, Vector((u0, v + s * b * (1 - lowz / h), z0 + lowz)), Vector((u1, v + s * b * (1 - lowz / h), z0 + lowz)),
                   0.04, 0.08, st["post"])
    if lod == 0:   # skis leaning on it, more on the view side, colours mixed
        n = g.S["furniture"]["rackSkis"]
        cols = [st["black"], st["tarp"], st["green"], st["black"], st["copper"], st["black"], st["ski"]]   # mixed, mostly dark (no flag set)
        for side, count in ((1, n), (-1, max(1, n // 2))):
            for i in range(count):
                uu = u0 + (u1 - u0) * (i + 0.6) / (count + 0.2)
                foot = Vector((uu, v + side * (b * 0.9), z0 + 0.005))
                rest = Vector((uu + 0.05 * side, v + side * 0.06, z0 + h + 0.01))
                d = (rest - foot).normalized()
                across = (U - d * d.dot(U)).normalized()
                prims.obox(mb, foot + d * 0.84, (d, across, d.cross(across).normalized()), (0.84, 0.09, 0.007),
                           cols[(i + (side < 0)) % len(cols)])   # a pair of skis, side by side


# ---------------------------------------------------------------- signs and lettering
def _letters(mb, text, centre, right, up, normal, height, max_w, style):
    """Flat letters from Blender's built-in font, `height` tall (capitals), no wider than max_w, on a plane (centre,
    right, up), a touch out along `normal`. Deterministic: the same font and resolution give the same triangles."""
    cu = bpy.data.curves.new("PatrolLetters", "FONT")
    cu.body = text
    cu.align_x, cu.align_y = "CENTER", "CENTER"
    cu.size = 1.0
    cu.resolution_u = 2
    ob = bpy.data.objects.new("PatrolLetters", cu)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    xs = [vv.co.x for vv in me.vertices]
    ys = [vv.co.y for vv in me.vertices]
    cap = max(ys) - min(ys)
    k = height / max(cap, 1e-6)
    k = min(k, max_w / max(max(xs) - min(xs), 1e-6))
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    me.calc_loop_triangles()
    c, r_, u_, n_ = Vector(centre), Vector(right), Vector(up), Vector(normal)
    for tri in me.loop_triangles:
        pts = []
        for i in tri.vertices:
            p = me.vertices[i].co
            pts.append(tuple(c + r_ * ((p.x - cx) * k) + u_ * ((p.y - cy) * k) + n_ * 0.003))
        mb.face(mb.verts_lift(pts), style, tuple(n_))
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    bpy.data.meshes.remove(me)


def _signs(mb, g, st, lod, close=False):
    S = g.S
    signs = {s_["id"]: s_ for s_ in S["signs"]}
    upf = g.upf
    out = m(S["close"]["board"]["butt"]) if close else 0.0   # the emblem stands off the pediment's boards
    sb = signs["SG1"]   # the SKI PATROL board on the pediment
    bx(mb, upf - 25, upf, sb["at"] - sb["width"] / 2, sb["at"] + sb["width"] / 2, sb["bottom"], sb["bottom"] + sb["height"],
       st["sign"], skip=("+0",))
    if lod == 0:
        _letters(mb, sb["text"], (m(upf - 25), m(sb["at"]), m(sb["bottom"] + sb["height"] / 2)), V, W, -U,
                 m(sb["height"]) * 0.52, m(sb["width"]) * 0.86, st["letters"])
    se = signs["SG2"]   # crossed red skis and a white cross over the board
    if lod <= 1:
        L_, wd = m(se["ski"][0]), m(se["ski"][1])
        a_ = math.radians(se["skiAngle"])
        c = Vector((m(upf) - 0.012 - out, m(se["at"]), m(se["centre"])))
        for s in (-1, 1):
            d = Vector((0.0, math.cos(a_), s * math.sin(a_)))
            prims.obox(mb, c + U * (-0.004 * s), (d, U.cross(d).normalized(), U), (L_ / 2, wd / 2, 0.006), st["ski"])
        cl, cw = m(se["cross"][0]) / 2, m(se["cross"][1]) / 2
        _cross(mb, (m(upf) - 0.024 - out, m(se["at"]), m(se["centre"])), -V, W, -U, cl, cw, 0.01, st["white"])
    bd = signs["SG3"]   # the patrol badge between W2 and W3
    hv = m(g.hv)
    cz, rr = m(bd["centre"]), m(bd["dia"]) / 2
    ua = m(bd["at"])
    if lod <= 1:
        prims.cylinder(mb, (ua, hv, cz), (ua, hv + 0.02, cz), rr, 16 if lod == 0 else 10, st["badge"], caps=(False, True))
        _cross(mb, (ua, hv + 0.02, cz), U, W, V, rr * 0.5, rr * 0.16, 0.004, st["white"])
        if lod == 0:   # the white ring
            n_ = 16
            for i in range(n_):
                a0, a1 = 2 * math.pi * i / n_, 2 * math.pi * (i + 1) / n_
                pts = [(ua + math.cos(a0) * rr * 0.78, hv + 0.022, cz + math.sin(a0) * rr * 0.78),
                       (ua + math.cos(a1) * rr * 0.78, hv + 0.022, cz + math.sin(a1) * rr * 0.78),
                       (ua + math.cos(a1) * rr * 0.86, hv + 0.022, cz + math.sin(a1) * rr * 0.86),
                       (ua + math.cos(a0) * rr * 0.86, hv + 0.022, cz + math.sin(a0) * rr * 0.86)]
                _q(mb, pts, st["white"], V)
    fa = signs["SG4"]   # FIRST AID under L3
    bx(mb, fa["at"] - fa["width"] / 2, fa["at"] + fa["width"] / 2, g.hv, g.hv + 20, fa["bottom"], fa["bottom"] + fa["height"],
       st["sign"], skip=("-1",))
    if lod == 0:
        _letters(mb, fa["text"], (m(fa["at"]), hv + 0.02, m(fa["bottom"] + fa["height"] / 2)), U, W, V,
                 m(fa["height"]) * 0.5, m(fa["width"]) * 0.86, st["letters"])


def _cross(mb, centre, right, up, normal, half_len, half_w, depth, style):
    """A plus-shaped plate: a bar each way, the vertical one whole and the horizontal one in two arms (no overlap)."""
    c, r_, u_, n_ = Vector(centre), Vector(right), Vector(up), Vector(normal)
    for a0, a1, b0, b1 in ((-half_w, half_w, -half_len, half_len), (-half_len, -half_w, -half_w, half_w),
                           (half_w, half_len, -half_w, half_w)):
        poly = [(a0, b0), (a1, b0), (a1, b1), (a0, b1)]
        prims.prism(mb, poly, c, r_, u_, n_, depth, style, caps=(False, True))


# ---------------------------------------------------------------- lights
def _lights(mb, g, st, lod, a):
    for li in g.S["lights"]:
        wf, _ = wall_frame(g, li["wall"])
        at = wall_a(g, li["wall"], li["at"])
        z = m(li["z"])
        name = f"light_{li['id'].lower()}"
        if li["kind"] == "lantern":
            pos, aim = _lantern(mb, wf, at, z, li, st, lod)
            kind = "point"
        elif li["kind"] == "barnShade":
            pos, aim = _barn_shade(mb, wf, at, z, li, st, lod)
            kind = "spot"
        else:
            pos, aim = fx.cage_sconce(mb, wf, at, z, st, lod)
            kind = "point"
        a.lights.append({"name": name, "kind": kind, "pos": [round(x, 4) for x in pos], "aim": [round(x, 4) for x in aim],
                         "kelvin": li["kelvin"], "lumens": li["lumens"], "rangeM": li["rangeM"], "coneDeg": li["coneDeg"],
                         "schedule": li["schedule"]})


def _lantern(mb, wf, at, z, li, st, lod):
    """A black wall lantern: a backplate and arm, a square cage of four corner posts round its glass, a pyramid roof
    and a finial (LOD0); the body, glass and roof (LOD1); a lens decal (LOD2). Its centre is the light."""
    bw, bh = m(li["body"][0]) / 2, m(li["body"][1]) / 2
    out = m(li["out"])
    if lod >= 2:
        fx.panel(mb, wf, at - bw, at + bw, z - bh, z + bh, 0.014, st["lens"])
        return wf.p(at, z, 0.02), (0.0, 0.0, -1.0)
    ea, en = Vector(wf.ea), Vector(wf.en)
    c = Vector(wf.p(at, z, out))

    def P(da, dz, dn):
        return c + ea * da + W * dz + en * dn
    fx._wbox(mb, wf, at - 0.045, at + 0.045, z - 0.06, z + 0.16, 0.0, 0.02, st["lantern"])          # backplate
    fx._wbox(mb, wf, at - 0.015, at + 0.015, z + 0.10, z + 0.13, 0.02, out - bw, st["lantern"])     # arm
    lo, hi = P(-bw - 0.012, -bh - 0.03, -bw - 0.012), P(bw + 0.012, -bh, bw + 0.012)
    prims.box(mb, tuple(map(min, lo, hi)), tuple(map(max, lo, hi)), st["lantern"])                  # base
    g_ = bw - 0.008
    for s_ in (-1, 1):   # glass on four sides
        _q(mb, [P(-g_, -bh, s_ * g_), P(g_, -bh, s_ * g_), P(g_, bh, s_ * g_), P(-g_, bh, s_ * g_)], st["lens"], en * s_)
        _q(mb, [P(s_ * g_, -bh, -g_), P(s_ * g_, -bh, g_), P(s_ * g_, bh, g_), P(s_ * g_, bh, -g_)], st["lens"], ea * s_)
    if lod == 0:
        for sa in (-1, 1):
            for sn in (-1, 1):
                lo, hi = P(sa * bw - 0.01, -bh, sn * bw - 0.01), P(sa * bw + 0.01, bh, sn * bw + 0.01)
                prims.box(mb, tuple(map(min, lo, hi)), tuple(map(max, lo, hi)), st["lantern"], skip=("-2", "+2"))
    rf = m(li["roof"])
    e = bw + 0.03
    corners = [P(-e, bh, -e), P(e, bh, -e), P(e, bh, e), P(-e, bh, e)]
    apex = P(0, bh + rf, 0)
    for i in range(4):
        p0, p1 = corners[i], corners[(i + 1) % 4]
        mid = (p0 + p1) / 2
        mb.face(mb.verts_lift([tuple(p0), tuple(p1), tuple(apex)]), st["lantern"], tuple(mid - c + W * 0.05))
    _q(mb, corners, st["lantern"], -W)
    if lod == 0:
        prims.cylinder(mb, tuple(apex - W * 0.01), tuple(apex + W * 0.05), 0.012, 6, st["lantern"], r1=0.004)
    return tuple(c), (0.0, 0.0, -1.0)


def _barn_shade(mb, wf, at, z, li, st, lod):
    """A black barn light over the deck: a round backplate, a gooseneck arm and a dish shade, its lens facing down;
    full cutoff. LOD0 the curved arm; LOD1 a straight one; none at LOD2 (the light record stays). z: the lens."""
    dia, sh = m(li["shade"][0]), m(li["shade"][1])
    reach = m(li["reach"])
    c = Vector(wf.p(at, z, reach))
    en = Vector(wf.en)
    if lod >= 2:
        return tuple(c), tuple(Vector(li["aim"]).normalized())
    prims.cylinder(mb, wf.p(at, z + 0.24, 0.0), wf.p(at, z + 0.24, 0.02), 0.06, 8 if lod == 0 else 5, st["housing"],
                   caps=(False, True))
    top = c + W * sh
    if lod == 0:
        prims.tube_path(mb, [Vector(wf.p(at, z + 0.24, 0.02)), Vector(wf.p(at, z + 0.31, reach * 0.55)),
                             top + W * 0.03], 0.012, 5, st["housing"])
    else:
        prims.cylinder(mb, wf.p(at, z + 0.24, 0.02), tuple(top), 0.012, 4, st["housing"], caps=(False, False))
    sides = 10 if lod == 0 else 6
    prims.cylinder(mb, tuple(top), tuple(c), 0.045, sides, st["housing"], r1=dia / 2, caps=(True, False))
    ring = prims.ring_points(c - W * 0.002, W, dia / 2 - 0.012, sides, math.pi / sides)
    prims.fan(mb, ring, tuple(c - W * 0.002), st["lens"], (0.0, 0.0, -1.0))   # the lens, under the dish
    return tuple(c - W * 0.002), tuple(Vector(li["aim"]).normalized())


# ---------------------------------------------------------------- furniture and props
def _furniture(mb, g, st, lod):
    F = g.S["furniture"]
    for pt in F["picnicTables"]:
        _picnic_table(mb, F["table"], m(pt["u"]), m(pt["v"]), math.radians(pt["yaw"]), st, lod)
    for b in F["benches"]:
        _bench(mb, g, b, st, lod)


def _picnic_table(mb, T, cu, cv, yaw, st, lod):
    """A classic picnic table with its benches: five top boards on cleats, a bench each side, A-frame legs at each end
    (LOD0, one plank a bench); slabs and legs (LOD1)."""
    cs, sn = math.cos(yaw), math.sin(yaw)
    ax, ay = Vector((cs, sn, 0.0)), Vector((-sn, cs, 0.0))

    def P(x, y, z):
        return Vector((cu, cv, 0.0)) + ax * x + ay * y + W * z
    L2 = m(T["length"]) / 2
    top, wid = m(T["top"]), m(T["width"])
    bw, bt = m(T["board"][0]), m(T["board"][1])
    bh, bwid = m(T["bench"][0]), m(T["bench"][1])
    off = m(T["benchOff"])

    def slab(x0, x1, y0, y1, z0, z1, style):
        c = P((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
        prims.obox(mb, c, (ax, ay, W), ((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2), style)
    if lod == 0:
        n = 5
        gap = (wid - n * bw) / (n - 1)
        for i in range(n):
            y0 = -wid / 2 + i * (bw + gap)
            slab(-L2, L2, y0, y0 + bw, top - bt, top, st["table"])
    else:
        slab(-L2, L2, -wid / 2, wid / 2, top - bt, top, st["table"])
    for s in (-1, 1):   # the benches: one wide plank each side
        slab(-L2, L2, s * off - bwid / 2, s * off + bwid / 2, bh - bt, bh, st["table"])
    spread = m(T["legSpread"]) / 2
    for x in (-L2 + 0.28, L2 - 0.28):
        for s in (-1, 1):
            prims.beam(mb, P(x, s * spread, 0.0), P(x, s * 0.16, top - bt), 0.038, 0.14, st["handle"], up=ax)
        if lod == 0:
            prims.beam(mb, P(x, -off - bwid / 2, bh - bt - 0.045), P(x, off + bwid / 2, bh - bt - 0.045), 0.038, 0.089,
                       st["handle"], up=W)
            prims.beam(mb, P(x, -wid / 2 + 0.04, top - bt - 0.045), P(x, wid / 2 - 0.04, top - bt - 0.045), 0.038, 0.089,
                       st["handle"], up=W)


def _bench(mb, g, b, st, lod):
    """A built-in bench: `wall` against a wall under its window, its seat on end supports and a back board on the
    siding; `rail` along the deck's view-edge railing, its back board on the railing posts."""
    seat, depth = b["seat"], b["depth"]
    if b["kind"] == "wall":
        hx = g.hu
        s = -1 if b["wall"] == "-u" else 1
        u_in, u_out = s * hx, s * (hx + depth)
        uo, ui = sorted((u_in, u_out))
        v0, v1 = b["from"], b["to"]
        if lod == 0:
            for k, (f0, f1) in enumerate(((0.0, 0.48), (0.52, 1.0))):   # two seat boards
                a_, b_ = uo + (ui - uo) * f0, uo + (ui - uo) * f1
                bx(mb, a_, b_, v0, v1, seat - 38, seat, st["table"])
            bx(mb, u_out, u_out - s * 25, v0, v1, seat - 140, seat - 38, st["handle"])          # apron
            bx(mb, u_in, u_in + s * 22, v0, v1, 620, 760, st["table"], skip=(("-0" if s > 0 else "+0"),))   # back board
        else:
            bx(mb, uo, ui, v0, v1, seat - 38, seat, st["table"])
        for vv in (v0, v1 - 38):   # end supports
            bx(mb, uo, ui, vv, vv + 38, 0, seat - 38, st["handle"], skip=("-2",))
        return
    ve = g.vDeck - g.S["railing"]["inset"] - g.S["railing"]["post"] / 2   # the railing's inner face
    v1, v0 = ve - 10, ve - 10 - depth
    u0, u1 = b["from"], b["to"]
    if lod == 0:
        for f0, f1 in ((0.0, 0.48), (0.52, 1.0)):
            bx(mb, u0, u1, v0 + depth * f0, v0 + depth * f1, seat - 38, seat, st["table"])
        bx(mb, u0, u1, v0, v0 + 25, seat - 140, seat - 38, st["handle"])
        bx(mb, u0, u1, ve - 32, ve - 10, 560, 700, st["table"])
    else:
        bx(mb, u0, u1, v0, v1, seat - 38, seat, st["table"])
    for uu in (u0, u1 - 38):
        bx(mb, uu, uu + 38, v0, v1, 0, seat - 38, st["handle"], skip=("-2",))


def _props(mb, g, st):
    """LOD0 only: the door mat, a snow shovel leaning on the porch railing, a broom against the wall by the door."""
    F = g.S["furniture"]
    mt = F["mat"]
    hx = m(g.hu)
    du, dv = m(mt["size"][1]), m(mt["size"][0]) / 2
    prims.box(mb, (-hx - 0.04 - du, m(mt["at"][1]) - dv, 0.0), (-hx - 0.04, m(mt["at"][1]) + dv, 0.012), st["mat"],
              skip=("-2",))
    R = g.S["railing"]
    sv = F["shovel"]
    lean = math.radians(sv["lean"])
    rest = Vector((m(g.upf + R["inset"] + R["cap"][0] / 2) + 0.005, m(sv["v"]), m(R["height"] - R["cap"][1]) + 0.02))
    d = Vector((-math.sin(lean), 0.0, math.cos(lean)))
    foot = rest - d * (rest.z / d.z)                               # where the blade's edge meets the floor
    blade_top = foot + d * 0.38
    prims.obox(mb, (foot + blade_top) / 2, (d, V, d.cross(V).normalized()), (0.19, 0.21, 0.006), st["blade"])
    prims.cylinder(mb, tuple(blade_top), tuple(rest + d * 0.12), 0.016, 6, st["handle"])
    grip = rest + d * 0.12
    prims.cylinder(mb, tuple(grip - V * 0.06), tuple(grip + V * 0.06), 0.016, 6, st["blade"])   # the D-grip's bar
    bm = F["broom"]
    lean = math.radians(bm["lean"])
    top = Vector((-hx - 0.02, m(bm["v"]), m(bm.get("top", 1250))))
    d = Vector((math.sin(lean), 0.0, math.cos(lean)))             # leaning in, toward the wall (+u)
    foot = top - d * (top.z / d.z)
    head = foot + d * 0.16
    prims.cylinder(mb, tuple(head), tuple(top), 0.014, 6, st["handle"])
    prims.obox(mb, foot + d * 0.08, (d, V, d.cross(V).normalized()), (0.08, 0.16, 0.025), st["bristle"])


# ---------------------------------------------------------------- sockets
def _sockets(a, g):
    S = g.S
    d1 = g.ops["D1"]
    wf, _ = wall_frame(g, d1["wall"])
    a.sockets["door"] = wf.p(wall_a(g, d1["wall"], d1["at"]), 0.0)
    sb = [s_ for s_ in S["signs"] if s_["id"] == "SG1"][0]
    a.sockets["label"] = (m(g.upf - 25), m(sb["at"]), m(sb["bottom"] + sb["height"] / 2))
    ch = S["chimney"]
    a.sockets["chimney"] = (m(ch["u"]), m(ch["v"]), m(ch["top"] + ch["cap"][1]))
    for s_ in S["stairs"]:
        u0, d, r, tr, n_vis, n_all = g.stair(s_)
        a.sockets[f"stair_{s_['id'].lower()}"] = (m(u0 + d * (n_vis + 1) * tr), m(s_["at"]), m(g.grade))
    lt = S["leanTo"]
    a.sockets["toboggans"] = (m((g.hu + g.uLT) / 2), m(lt["v"][1]), m(g.grade))
    t = S["tower"]
    a.sockets["tower_top"] = (m(t["u"]), m(t["v"]), m(g.grade + t["height"]))
    for lt_ in a.lights:
        a.sockets[lt_["name"]] = tuple(lt_["pos"])
