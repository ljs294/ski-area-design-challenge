"""CSE Super Lynx fan gun: the platform tower (task 4.33, build 3 of 3; the head is build 1, the carriage build 2).

A round galvanised pipe mast (220) on a round concrete pier that just breaks the snow, a flange and a slewing ring at
its top, and on the ring a compact swivel: a saddle carrying one slim round-tube U whose arm ends hold the head's
pivot pins at 5.5 m. Beside the mast, on the gun's right, a grated basket with its top rail just under the barrel,
open on the mast's side; U step loops welded up the pipe's front, ending under the deck. The shared equipment sits low: the
compressor lying across a shelf under its little shroud (0.8 m), the control box under the basket (1.25 m), the
beacon and work light on the U's left arm. One blue insulated water hose runs up the mast from a fixed cam inlet at
1 m (the hydrant and its hose are not part of the model) to a clip at 2.0 m, then hangs free beside the mast up to the
barrel, where it carries straight on as the barrel's own hose (the head's tower version, cse_super_lynx_head_tower,
from a clamp on the flare's lip): one hose. The air goes into the pipe at 1.9 m and through a rotary union in the
swivel, and up the U's left arm to the head's pivot, as on the carriage. Owner decisions: Gate 1 Rev G and the Gate 2
mark-ups (Rev H), 2026-12-01 PT.

Dimensions: the "tower" block of cse_super_lynx.json, generated from the local spec (mm; x forward, the way the gun
fires at park; y the gun's right; z up; origin on the snow at the mast's axis). The asset's frame is the same (U, V,
W). Moving parts:
  swivel  turns about W at the slewing ring, inside the stop (dims yawMin..yawMax; park parkYaw); the head rides it.
  spring  the tilt spring and its rod (on the swivel), aimed at the head's lug, as on the carriage.
  tilt    rides the head's tilt about V at the pivot (the head's power lead); drawn at tilt 0, as the head is.
  hose    the free water hose, drawn at park and the rest tilt; the game re-shapes it, taut, between its sockets
          (hose_clip, fixed; hose_end, riding the tilt: the end of the head's tower version's hose); its length
          changes with the pose.
Tycoon (T3): bright galvanising, the beacon 1.3x, the big e-stop, a black number plate at eye level,
the blue hose; step loops welded to the pipe; no yellow rail caps (owner).
"""
import math

from mathutils import Vector

from liftkit import prims
from liftkit.export import Asset
from liftkit.mesh import MeshBuilder, Style

import cse_super_lynx_carriage as car
import cse_super_lynx_equipment as eq

KIND = "fangun"
LODS = 4
SPEC = "cse_super_lynx.json"
TARGETS = (3400, 500, 44, 8)    # the mount's share of the whole gun (owner 2026-11-30: the carriage's or less)

U, V, W = eq.U, eq.V, eq.W
# round tubes drawn finer than the shared drawer's four sides: name -> (sides, rounds of corner cutting)
ROUND = {"cradle U": (8, 0), "water hose": (6, 2), "water hose, free end": (6, 1)}
SPRING = ("tilt spring", "tilt rod")


def styles(lod):
    st = eq.styles(lod)
    st["hose_blue"] = Style("hose_blue", snow=0.2)
    st["concrete"] = Style("concrete", snow=0.6)
    return st


def find(parts, name):
    return eq.find(parts, name)


def tube(mb, f, P, s, sides, rounds, pts=None):
    q = [P.p(p) for p in (pts or f["pts"])]
    for _ in range(rounds):
        q = eq.chaikin(q)
    caps = tuple(f.get("caps", (False, False)))
    if len(q) == 2:
        prims.cylinder(mb, q[0], q[1], f["d"] / 2000.0, sides, s, caps=caps)
    else:
        prims.tube_path(mb, q, f["d"] / 2000.0, sides, s, caps=False, smooth=True)


def draw0(mb, f, P, st, tris):
    """One part at LOD0: the shared drawer, or a finer round tube."""
    t0 = mb.tri_count()
    if f["name"] in ROUND:
        tube(mb, f, P, eq.style_of(f, st), *ROUND[f["name"]])
    else:
        eq.draw(mb, f, P, st)
    tris[f["name"]] = mb.tri_count() - t0


def thin(pts, keep):
    """Every `keep`-th point of a path, its two ends kept."""
    out = pts[::keep]
    return out if out[-1] == pts[-1] else out + [pts[-1]]


def lod0(spec, P, st, mbs, tris):
    t = spec["tower"]
    pz, rest = t["pivot"]["z"], t["pivot"]["rest_tilt_deg"]
    by = {"fixed": mbs["body"], "yaw": mbs["swivel"], "tilt": mbs["tilt"], "flex": mbs["hose"]}
    for f in t["parts"]:
        if eq.skipped(f) or f["name"] in SPRING:
            continue
        draw0(by[f["pivot"]], f, P, st, tris)
    ends = car.spring(mbs["spring"], t["parts"], P, st, pz, rest, 0)
    tris["tilt spring"] = mbs["spring"].tri_count()
    return ends


def lod1(spec, P, st, mbs):
    """To 40 m: the mast, pier and ring; the basket as its deck, posts and rails; the step loops as flat steps; the
    compressor as one cylinder under its shroud; the box; the hoses coarser; the U, beacon and junction box."""
    t = spec["tower"]
    parts = t["parts"]
    pz, rest = t["pivot"]["z"], t["pivot"]["rest_tilt_deg"]
    b, g = mbs["body"], st["galv"]
    pier = find(parts, "pier")
    prims.cylinder(b, P.p(pier["pts"][0]), P.p(pier["pts"][1]), 0.45, 6, st["concrete"], caps=(False, True))
    m = find(parts, "mast")
    prims.cylinder(b, P.p(m["pts"][0]), P.p(m["pts"][1]), m["d"] / 2000.0, 6, g, caps=(False, False))
    fl, race = find(parts, "mast flange"), find(parts, "slewing ring, fixed race")
    prims.cylinder(b, P.p(fl["pts"][0]), P.p(race["pts"][1]), fl["d"] / 2000.0, 6, g, caps=(True, True))
    # the basket: the deck as a slab, its posts and rails
    fr = find(parts, "deck frame")["pts"]
    xs, ys = [q[0] for q in fr], [q[1] for q in fr]
    z0 = fr[0][2]
    prims.obox(b, P.p(((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, z0 + 15.0)), (U, V, W),
               ((max(xs) - min(xs)) / 2000.0, (max(ys) - min(ys)) / 2000.0, 0.045), st["steel"])
    bs = find(parts, "beam saddle")
    prims.obox(b, P.p(bs["c"]), (U, V, W), tuple(v / 2000.0 for v in bs["size"]), g, skip=("-1",))
    for n in ("rail post 1", "rail post 2", "rail post 3", "rail post 4", "inner post 1", "inner post 2"):
        f = find(parts, n)
        prims.cylinder(b, P.p(f["pts"][0]), P.p(f["pts"][1]), f["d"] / 2000.0, 3, g, caps=(False, False))
    for n in ("top rail", "mid rail"):
        f = find(parts, n)
        prims.tube_path(b, [P.p(q) for q in f["pts"]], f["d"] / 2000.0, 3, g, caps=False, smooth=True)
    # the step loops: each the flat step its loop encloses, both faces
    for f in parts:
        if f["name"].startswith("step loop"):
            q = [P.p(p) for p in f["pts"]]
            for out in (W, -W):
                prims.quad(b, q if out is W else q[::-1], g.but(smooth=False), out)
    # the compressor lying across, under its shroud, on its shelf
    cowl, cap = find(parts, "fan cowl"), find(parts, "intake cap")
    r = find(parts, "compressor body")["d"] / 2000.0
    prims.cylinder(b, P.p(cowl["pts"][1]), P.p(cap["pts"][1]), r, 5, st["blue"], caps=(True, True))
    for n in ("shroud", "shelf tray"):
        f = find(parts, n)
        if f["kind"] == "quad":
            q = [P.p(p) for p in f["pts"]]
            for out in (W, -W):
                prims.quad(b, q, st["stainless"].but(smooth=False), out)
        else:
            prims.obox(b, P.p(f["c"]), (U, V, W), tuple(v / 2000.0 for v in f["size"]), g, skip=("-2", "-0", "+0", "-1", "+1"))
    cb = find(parts, "control box")
    prims.obox(b, P.p(cb["c"]), (U, V, W), tuple(v / 2000.0 for v in cb["size"]), st["stainless"], skip=("-2",))
    for n in ("e-stop", "number plate"):   # the box's two accents: a red and a black patch on its face
        f = find(parts, n)
        c = P.p(f["pts"][0] if "pts" in f else f["c"]) + V * 0.006
        hu, hw = ((f["d"] / 2000.0 * 1.2,) * 2) if "pts" in f else (f["size"][0] / 2000.0, f["size"][2] / 2000.0)
        prims.quad(b, [c - U * hu - W * hw, c + U * hu - W * hw, c + U * hu + W * hw, c - U * hu + W * hw],
                   eq.style_of(f, st).but(smooth=False), V)
    wh = find(parts, "water hose")
    tube(b, wh, P, st["hose_blue"], 4, 0)
    ah = find(parts, "air hose")
    prims.cylinder(b, P.p(ah["pts"][3]), P.p(ah["pts"][-2]), ah["d"] / 2000.0, 3, st["rubber"], caps=(False, False))
    # the swivel: the U, its saddle, the beacon and the junction box
    s = mbs["swivel"]
    u = find(parts, "cradle U")
    prims.tube_path(s, [P.p(q) for q in thin(u["pts"], 2)], u["d"] / 2000.0, 3, g, caps=False, smooth=True)
    sd = find(parts, "U saddle")
    prims.obox(s, P.p(sd["c"]), (U, V, W), tuple(v / 2000.0 for v in sd["size"]), g, skip=("-2",))
    bm, bc = find(parts, "beacon mast"), find(parts, "beacon")
    prims.cylinder(s, P.p(bm["pts"][0]), P.p(bc["pts"][0]), 0.02, 3, st["steel"], caps=(False, False))
    prims.cylinder(s, P.p(bc["pts"][0]), P.p(bc["pts"][1]), bc["d"] / 2000.0, 5, st["amber"], caps=(False, True))
    jb = find(parts, "junction box")
    prims.obox(s, P.p(jb["c"]), (U, V, W), tuple(v / 2000.0 for v in jb["size"]), st["stainless"])
    hf = find(parts, "water hose, free end")
    tube(mbs["hose"], hf, P, st["hose_blue"], 4, 0, pts=thin(hf["pts"], 2))
    return car.spring(mbs["spring"], parts, P, st, pz, rest, 1)


def lod2(spec, P, st, mbs):
    """To 150 m: the mast as a three-sided prism, the deck slab, the compressor and the hose as three-sided sticks, the
    box's outer face and top, and the U as two bent sticks on the swivel."""
    parts = spec["tower"]["parts"]
    b, g = mbs["body"], st["galv"]
    m = find(parts, "mast")
    prims.cylinder(b, P.p((0, 0, 0)), P.p(find(parts, "slewing ring, fixed race")["pts"][1]), m["d"] / 2000.0 * 1.2, 3, g, caps=(False, False))
    fr = find(parts, "deck frame")["pts"]
    xs, ys = [q[0] for q in fr], [q[1] for q in fr]
    prims.obox(b, P.p(((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, fr[0][2] + 15.0)), (U, V, W),
               ((max(xs) - min(xs)) / 2000.0, (max(ys) - min(ys)) / 2000.0, 0.045), st["steel"], skip=("-2",))
    cowl, cap = find(parts, "fan cowl"), find(parts, "intake cap")
    prims.cylinder(b, P.p(cowl["pts"][1]), P.p(cap["pts"][1]), find(parts, "compressor body")["d"] / 2000.0, 3, st["blue"], caps=(False, False))
    cb = find(parts, "control box")
    prims.obox(b, P.p(cb["c"]), (U, V, W), tuple(v / 2000.0 for v in cb["size"]), st["stainless"], skip=("-2", "-1", "-0", "+0"))
    wh = find(parts, "water hose")
    prims.cylinder(b, P.p(wh["pts"][0]), P.p(wh["pts"][-1]), wh["d"] / 2000.0, 3, st["hose_blue"], caps=(False, False))
    u = find(parts, "cradle U")["pts"]
    prims.tube_path(mbs["swivel"], [P.p(u[0]), P.p(u[len(u) // 2]), P.p(u[-1])], 0.04, 3, g, caps=False, smooth=False)


def lod3(spec, P, st, mbs):
    """To 600 m: a three-sided mast and the deck's top, 8 triangles. With no U at this level the mast runs on to just
    under the head's pivot, inside the barrel, so the head never floats over it (the axis stays inside at any tilt)."""
    parts = spec["tower"]["parts"]
    b = mbs["body"]
    prims.cylinder(b, P.p((0, 0, 0)), P.p((0, 0, spec["tower"]["pivot"]["z"] - 100.0)), 0.18, 3, st["galv"], caps=(False, False))
    fr = find(parts, "deck frame")["pts"]
    xs, ys, z = [q[0] for q in fr], [q[1] for q in fr], fr[0][2] + 60.0
    prims.quad(b, [P.p((min(xs), min(ys), z)), P.p((max(xs), min(ys), z)), P.p((max(xs), max(ys), z)), P.p((min(xs), max(ys), z))],
               st["steel"].but(smooth=False), W)


def build(spec, lod, stage):
    st = styles(lod)
    P = eq.Place()
    t = spec["tower"]
    a = Asset("cse_super_lynx_tower")
    mbs = {k: MeshBuilder() for k in ("body", "swivel", "spring", "tilt", "hose")}
    tris = {}
    if lod == 0:
        ends = lod0(spec, P, st, mbs, tris)
    elif lod == 1:
        ends = lod1(spec, P, st, mbs)
    else:
        (lod2 if lod == 2 else lod3)(spec, P, st, mbs)
        ends = None

    pv, piv = t["pivot"], t["pivots"]
    a.body = mbs["body"]
    yaw_at, tilt_at = P.p(piv["yaw"]["at"]), P.p(piv["tilt"]["at"])
    hose = t["hose"][0]
    if mbs["swivel"].tri_count():
        a.parts["swivel"] = mbs["swivel"]
        # the clash sweep reaches the stop's far end both ways (the stop itself is in dims yawMin/yawMax, park parkYaw)
        a.pivots["swivel"] = {"pos": tuple(yaw_at), "axis": tuple(W), "reach": float(max(abs(v) for v in pv["yaw_range_deg"]))}
    if ends:
        a.parts["spring"] = mbs["spring"]
        a.pivots["spring"] = {"pos": tuple(ends[0]), "axis": tuple(V), "aim": True, "parent": "swivel"}
    if mbs["tilt"].tri_count():
        a.parts["tilt"] = mbs["tilt"]
        a.pivots["tilt"] = {"pos": tuple(tilt_at), "axis": tuple(V), "parent": "swivel"}
    if mbs["hose"].tri_count():
        a.parts["hose"] = mbs["hose"]
        a.pivots["hose"] = {"pos": tuple(P.p(hose["clip"]["at"])), "axis": tuple(W), "flex": True}
        # its centreline as drawn (smoothed as the LOD0 tube is): parked (dims parkYaw, the rest tilt), where its meshes are
        # built, and (Gate 3) at every pose of the baked table, hose_s<i>_t<j> by grid index from yawMin and tiltMin (the
        # stop runs both sides of 0); the game blends the four nearest
        def drawn(pts):
            q = [P.p(p) for p in pts]
            for _ in range(ROUND[hose["name"]][1]):
                q = eq.chaikin(q)
            return [tuple(v) for v in q]
        a.paths = {"hose_park": drawn(find(t["parts"], hose["name"])["pts"])}
        tab = t["hose_table"]
        (s0, s1, ds), (t0, t1, dt) = tab["swivel"], tab["tilt"]
        assert (s0, s1) == tuple(pv["yaw_range_deg"]) and (t0, t1) == tuple(pv["tilt_deg"]), "the hose table covers the stop and the tilt"
        k = 0
        for i, sw in enumerate(range(s0, s1 + 1, ds)):
            for j, tl in enumerate(range(t0, t1 + 1, dt)):
                a.paths[f"hose_s{i:02d}_t{j:02d}"] = drawn(tab["shapes"][k])
                k += 1
        assert k == len(tab["shapes"]), f"the hose table has {len(tab['shapes'])} shapes, its grid {k}"
        a.dims.update({"hoseGridSwivel": ds, "hoseGridTilt": dt})
    so = t["sockets"]
    a.sockets = {
        "head": tuple(P.p(so["head"]["at"])),               # the head's pivot: it tilts about V here, and turns with the swivel
        "power": tuple(P.p(so["power"]["at"])),             # the junction box on the tilt axis
        "water_in": tuple(P.p(so["water_in"]["at"])),       # the fixed cam inlet's open face: the hydrant's hose plugs in here
        "hose_clip": tuple(P.p(hose["clip"]["at"])),        # the free hose's start, leaving its clip straight up
        "hose_end": tuple(P.p(hose["end"]["at"])),          # its end at the head's tower version's hose end on the lip, at tilt 0 (rides the tilt)
        "air_out": tuple(P.p(so["air_out"]["at"])),         # the air line's end at the head's left pivot
    }
    a.socket_parents = {"head": "swivel", "power": "swivel", "air_out": "swivel", "hose_end": "tilt"}
    if ends:
        a.sockets["tilt_base"], a.sockets["tilt_top"] = tuple(ends[0]), tuple(ends[1])   # the spring's ends at rest
        a.socket_parents.update({"tilt_base": "swivel", "tilt_top": "swivel"})
    a.dims.update({"pivotZ": pv["z"], "restTilt": pv["rest_tilt_deg"], "tiltMin": pv["tilt_deg"][0], "tiltMax": pv["tilt_deg"][1],
                   "yawMin": pv["yaw_range_deg"][0], "yawMax": pv["yaw_range_deg"][1], "parkYaw": pv["park_deg"],
                   "mastD": find(t["parts"], "mast")["d"], "hoseD": hose["d"], "hoseBendR": hose["bend_r"],
                   # the way the free hose leaves its ferrule at tilt 0 (it leaves its clip straight up, +W)
                   "hoseEndDirU": hose["end"]["dir"][0], "hoseEndDirV": hose["end"]["dir"][1], "hoseEndDirW": hose["end"]["dir"][2]})
    counts = {k: mb.tri_count() for k, mb in mbs.items()}
    a.part_tris = {k: v for k, v in counts.items() if v}
    total = sum(counts.values())
    print(f"cse_super_lynx_tower LOD{lod}: " + ", ".join(f"{k} {v}" for k, v in counts.items()) + f"; total {total} (target {TARGETS[lod]})",
          flush=True)
    if lod == 0 and stage == "cost":
        for k, v in sorted(tris.items(), key=lambda kv: -kv[1]):
            print(f"   {v:4d}  {k}", flush=True)
    if total > TARGETS[lod]:
        if lod == 0:
            for k, v in sorted(tris.items(), key=lambda kv: -kv[1])[:25]:
                print(f"   {v:4d}  {k}", flush=True)
        raise SystemExit(f"cse_super_lynx_tower LOD{lod}: {total} triangles, over the mount's share {TARGETS[lod]}")
    return a
