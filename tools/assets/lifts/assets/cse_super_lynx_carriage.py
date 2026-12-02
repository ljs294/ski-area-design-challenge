"""CSE Super Lynx fan gun: the wheeled carriage (task 4.33, build 2 of 3; the head is build 1, the tower follows).

The newer manual carriage, from photos: a galvanised A-frame (a square front cross tube, two members from its ends to
an apex under the control box, and a single beam back to a plug-in tail with a steerable castor on a drawbar); two
front wheels far outboard on sliding stub axles; a round front bar; three side-wind jacks in their sleeves; and the
two side frames (formed-plate hook, bolted cover plates, brace, two legs, post, pivot plate) that carry the head's
pivot. It carries the shared equipment (cse_super_lynx_equipment). On the carriage the gun only tilts: its heading is
the placement's yaw (owner, 2026-11-29).

Dimensions: the "carriage" block of cse_super_lynx.json, generated from the local spec (Rev D: Gate 1 Rev C plus the
owner's Gate 2 round, 2026-11-30; mm; x forward, y the gun's right, z up; origin on the ground under the head's
pivot). The asset's frame is the same: U forward (the way it fires), V the gun's right, W up, origin on the ground
under the pivot. The head (cse_super_lynx_head, origin at its pivot) sits on the `head` socket and tilts about V
there; it rests at `restTilt` degrees, nozzle up. Tycoon (T3): three smooth, big wheels (600 x 290 against the
photo's 530 x 254), bright galvanising, a red tow ring.
"""
import math

from mathutils import Vector

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import MeshBuilder

import cse_super_lynx_equipment as eq

KIND = "fangun"
LODS = 4
SPEC = "cse_super_lynx.json"
TARGETS = (3400, 500, 44, 8)    # the mount's share of the whole gun's 7,600 / 1,340 / 120 / 16 (owner 2026-11-30; the
                                # head takes 4,200 / 840 / 80 / 8); the build fails past it

U, V, W = eq.U, eq.V, eq.W

# LOD1 (to 40 m): the frame's main members as plain beams, first point to last
BEAMS = ("front cross tube", "converging member left", "converging member right", "side rail left", "side rail right",
         "side post left", "side post right", "side brace left", "side brace right", "front leg left", "front leg right",
         "drawbar", "A strut")


def tilted(q, pz, deg):
    """A point that rides with the head (mm, given at tilt 0), at a nozzle-up tilt about the pivot's axis."""
    a = math.radians(deg)
    x, z = q[0], q[2] - pz
    return [x * math.cos(a) - z * math.sin(a), q[1], pz + x * math.sin(a) + z * math.cos(a)]


def spring(mb, parts, P, st, pz, rest, lod):
    """The tilt spring and its rod, drawn to the head's lug at the rest tilt. Returns its two ends (m)."""
    sp, rod = eq.find(parts, "tilt spring"), eq.find(parts, "tilt rod")
    base, top = rod["pts"][0], tilted(sp["pts"][1], pz, rest)
    mid = [(a + b) / 2 for a, b in zip(base, top)]
    if lod == 0:
        prims.cylinder(mb, P.p(mid), P.p(top), sp["d"] / 2000.0, 6, st["black"], caps=(True, False))
        prims.cylinder(mb, P.p(base), P.p(mid), rod["d"] / 2000.0, 4, st["stainless"], caps=(False, False))
    else:
        prims.cylinder(mb, P.p(base), P.p(top), sp["d"] / 2000.0, 3, st["black"], caps=(False, False))
    return P.p(base), P.p(top)


def chassis(mb, sp, spec, P, st, lod, tris):
    """The frame into `mb`; the tilt spring and its rod into `sp`, their own part (the game aims it at the head's lug)."""
    c = spec["carriage"]
    parts = [f for f in c["parts"] if f["group"] == "chassis"]
    pz, rest = c["pivot"]["z"], c["pivot"]["rest_tilt_deg"]
    if lod == 0:
        for f in parts:
            if eq.skipped(f) or f["name"] in ("tilt spring", "tilt rod"):
                continue
            t0 = mb.tri_count()
            eq.draw(mb, f, P, st)
            tris[f["name"]] = mb.tri_count() - t0
        ends = spring(sp, parts, P, st, pz, rest, lod)
        tris["tilt spring"] = sp.tri_count()
        return ends
    if lod == 1:
        for f in parts:
            if f["kind"] == "wheel":   # eight sides, a chamfered shoulder, a flat rim disc
                eq.wheel(mb, P.p(f["c"]), f, 8, st, lod=1)
        post = eq.find(parts, "kingpin post")
        for name in BEAMS:
            f = eq.find(parts, name)
            a, b = P.p(f["pts"][0]), P.p(f["pts"][-1])
            if name == "A strut":   # on to the post (the arm between them is not drawn here)
                b = P.p((post["pts"][0][0], 0.0, f["pts"][-1][2]))
            eq.rhs(mb, [a, b], f["d"], st[f["colour"]], ends=(False, False))
        beam, tail = eq.find(parts, "single beam"), eq.find(parts, "tail beam")
        eq.rhs(mb, [P.p(beam["pts"][0]), P.p(tail["pts"][-1])], beam["d"], st["galv"], ends=(False, False))
        bar = eq.find(parts, "front bar")["pts"]
        prims.tube_path(mb, [P.p(bar[k]) for k in (0, 3, 4, 7)], eq.find(parts, "front bar")["d"] / 2000.0, 3, st["galv"],
                        caps=False, smooth=True)
        prims.cylinder(mb, P.p(post["pts"][0]), P.p(post["pts"][1]), post["d"] / 2000.0, 4, st["galv"], caps=(False, True))
        fork = eq.find(parts, "castor fork")   # one beam from the post's foot to the axle, so the post does not float
        eq.rhs(mb, [P.p(post["pts"][0]), P.p(fork["pts"][-1])], fork["d"], st["galv"], ends=(False, False))
        for f in parts:
            if f["name"].endswith("jack body"):   # down to the ground: body and leg as one
                top = f["c"][2] + f["size"][2] / 2.0
                prims.box(mb, P.p((f["c"][0] - 30.0, f["c"][1] - 30.0, 0.0)), P.p((f["c"][0] + 30.0, f["c"][1] + 30.0, top)), st["galv"],
                          skip=("-2", "+2"))
            if f["name"].startswith(("hook cheek", "cover plate")) and f["name"].endswith("outer"):   # the side frames' plates
                poly = [(a / 1000.0, b / 1000.0) for a, b in f["poly"]]
                prims.plate(mb, poly, P.p((0.0, f["y"] - f["t"] / 2.0, 0.0)), U, W, V, f["t"] / 1000.0, st["galv"])
        ring = eq.find(parts, "tow ring")   # the red tow ring stays, as a flat patch
        rc, ra, rb = ring["c"], ring["a"], ring["b"]
        prims.quad(mb, [P.p((rc[0] - ra, rc[1] - rb, rc[2])), P.p((rc[0] + ra, rc[1] - rb, rc[2])), P.p((rc[0] + ra, rc[1] + rb, rc[2])),
                        P.p((rc[0] - ra, rc[1] + rb, rc[2]))], st["red"].but(smooth=False), W)
        return spring(sp, parts, P, st, pz, rest, lod)
    if lod == 2:   # to 150 m: three wheels as solid blocks, the frame as one wedge, each side frame as a triangle
        wh = c["wheels"]
        for f in parts:
            if f["kind"] == "wheel":   # closed: two loose discs read as plates from above, an open side as a hole
                prims.obox(mb, P.p(f["c"]), (U, V, W), (f["d"] / 2000.0 * 0.92, f["w"] / 2000.0, f["d"] / 2000.0),
                           st["tyre"], ("-2",))
        # the frame: wide at the front wheels, narrowing to the castor (its top and two sides), so the wheels sit on it
        z = eq.find(parts, "single beam")["pts"][0][2]
        yf = wh["track"] / 2.0 - wh["front"]["w"] / 2.0
        xf, xr = wh["front_x"] + 110.0, wh["rear_x"]
        t = mb.verts_lift([P.p((xf, -yf, z + 70.0)), P.p((xf, yf, z + 70.0)), P.p((xr, 60.0, z + 70.0)), P.p((xr, -60.0, z + 70.0))])
        lo = mb.verts_lift([P.p((xf, -yf, z - 70.0)), P.p((xf, yf, z - 70.0)), P.p((xr, 60.0, z - 70.0)), P.p((xr, -60.0, z - 70.0))])
        mb.face(t, st["galv"], tuple(W))
        mb.face([t[1], t[2], lo[2], lo[1]], st["galv"], tuple(V))
        mb.face([t[0], t[3], lo[3], lo[0]], st["galv"], tuple(-V))
        rail = eq.find(parts, "side rail left")["pts"]
        for s in (-1.0, 1.0):
            y = s * c["side_frame_y"]
            tri = [P.p((rail[0][0], y, rail[0][2])), P.p((rail[1][0], y, rail[1][2])), P.p((0.0, y, pz))]
            for out in (-1.0, 1.0):
                mb.face(mb.verts_lift(tri), st["galv"], tuple(V * out))
        return None
    # LOD3 (to 600 m): a closed three-sided wedge under the head, 8 triangles, never see-through
    wh = c["wheels"]
    half, top = wh["track"] / 2.0, pz * 0.8
    f0 = mb.verts_lift([P.p((wh["front_x"], -half, 0.0)), P.p((wh["front_x"], half, 0.0)), P.p((wh["front_x"], 0.0, top))])
    f1 = mb.verts_lift([P.p((wh["rear_x"], -half * 0.3, 0.0)), P.p((wh["rear_x"], half * 0.3, 0.0)), P.p((wh["rear_x"], 0.0, top * 0.5))])
    mid = P.p(((wh["front_x"] + wh["rear_x"]) / 2.0, 0.0, top * 0.4))
    for k, out in ((0, -W), (1, V + W), (2, W - V)):
        k1 = (k + 1) % 3
        mb.face([f0[k], f0[k1], f1[k1], f1[k]], st["galv"], tuple(out))
    mb.face(f0, st["galv"], tuple(U))
    mb.face(f1, st["galv"], tuple(-U))
    del mid
    return None


def build(spec, lod, stage):
    st = eq.styles(lod)
    P = eq.Place()
    c = spec["carriage"]
    a = Asset("cse_super_lynx_carriage")
    body = MeshBuilder()
    sp = MeshBuilder()   # the tilt spring and rod: a part on its own pivot, so it can follow the head's tilt
    tris = {}
    before = body.tri_count()
    ends = chassis(body, sp, spec, P, st, lod, tris)
    n_chassis = body.tri_count() - before + sp.tri_count()
    etris = {}
    n_equipment = eq.build(body, spec, st, lod, P, etris) if lod <= 2 else 0

    a.body = body
    pv, wh = c["pivot"], c["wheels"]
    a.sockets = {
        "head": tuple(P.p(c["sockets"]["head"])),       # the head's pivot: it tilts about V here
        "power": tuple(P.p(c["sockets"]["power"])),     # the red plug's free end
    }
    if ends:
        a.sockets["tilt_base"], a.sockets["tilt_top"] = tuple(ends[0]), tuple(ends[1])   # the spring's ends at rest
        # the spring turns about its base and stretches to the head's lug: the game aims it (no clash range, like a plumb part)
        a.parts["spring"] = sp
        a.pivots["spring"] = {"pos": tuple(ends[0]), "axis": tuple(V), "aim": True}
    a.dims.update({"track": wh["track"], "wheelbase": wh["front_x"] - wh["rear_x"], "pivotZ": pv["z"], "wheelD": wh["front"]["d"],
                   "restTilt": pv["rest_tilt_deg"], "tiltMin": pv["tilt_deg"][0], "tiltMax": pv["tilt_deg"][1]})
    a.part_tris = {"chassis": n_chassis, "equipment": n_equipment}
    a.budget_targets = {"chassis": TARGETS[0] - 760, "equipment": 760} if lod == 0 else {}
    total = body.tri_count() + sp.tri_count()
    print(f"cse_super_lynx_carriage LOD{lod}: chassis {n_chassis}, equipment {n_equipment}; total {total} "
          f"(target {TARGETS[lod]})", flush=True)
    if lod == 0 and stage == "cost":   # the per-part table (build_lifts --stage cost)
        for k, v in sorted({**tris, **etris}.items(), key=lambda kv: -kv[1]):
            print(f"   {v:4d}  {k}", flush=True)
    if total > TARGETS[lod]:
        if lod == 0:
            for k, v in sorted({**tris, **etris}.items(), key=lambda kv: -kv[1])[:25]:
                print(f"   {v:4d}  {k}", flush=True)
        raise SystemExit(f"cse_super_lynx_carriage LOD{lod}: {total} triangles, over the mount's share {TARGETS[lod]}")
    return a
