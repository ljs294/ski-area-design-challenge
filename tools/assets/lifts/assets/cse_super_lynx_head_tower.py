"""The CSE Super Lynx head's tower version (task 4.33, build 3; owner, Gate 2 mark-up 2026-12-01): the head with its rear
water hose drawn in the tower's blue hose back under the barrel to a clamp on the flare's lip, where the tower's free
water hose carries on along its last chord, so the two read as one hose pinned to the barrel. No cam coupling, ferrule
or pull rings. The edits are the spec's tower.head block (head drawing frame); the carriage keeps cse_super_lynx_head.
Its `hose` socket is the hose's end at the lip; its `hoseEndDir*` dims the way the free hose leaves it (head frame)."""
import copy

import cse_super_lynx_head as head

KIND = "fangun"
LODS = 4
SPEC = head.SPEC
TARGETS = head.TARGETS


def tower_spec(spec):
    """The head's spec with the tower block's edits: parts dropped by name, replaced field by field, added; hose_end."""
    ed = spec["tower"]["head"]
    out = copy.deepcopy(spec)
    fits = []
    for f in out["fittings"]:
        if f["name"] in ed["drop"]:
            continue
        if f["name"] in ed["replace"]:
            f = {**f, **copy.deepcopy(ed["replace"][f["name"]])}
        fits.append(f)
    names = {f["name"] for f in spec["fittings"]}
    missing = [n for n in list(ed["drop"]) + list(ed["replace"]) if n not in names]
    assert not missing, f"tower.head names parts the head doesn't have: {missing}"
    out["fittings"] = fits + copy.deepcopy(ed["add"])
    out["hose_end"] = ed["hose_end"]
    return out


def build(spec, lod, stage):
    sp = tower_spec(spec)
    a = head.build(sp, lod, stage, asset_id="cse_super_lynx_head_tower")
    H = head.Head(sp)
    d = H.d(*sp["hose_end"]["dir"])   # the drawing's direction in the asset's frame
    a.dims.update({"hoseEndDirU": round(d[0], 4), "hoseEndDirV": round(d[1], 4), "hoseEndDirW": round(d[2], 4)})
    return a
