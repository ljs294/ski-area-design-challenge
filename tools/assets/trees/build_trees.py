"""Builds the species library in Blender, with no manual steps (0.5 §3, TR1, TR2, TR4).

    blender -b --factory-startup --python tools/assets/trees/build_trees.py -- [--out DIR] [--render DIR] [--species id,id]

For every species in species.json it makes 3 variants x 3 LODs, deterministically (seeded by species
and variant), and exports one FBX per variant with objects <id>_v<N>_LOD0..2 (Unity groups them into an
LODGroup) plus the generated textures. Trees are a branching skeleton with textured bark, dressed with
alpha-textured cards: needle sprays (conifers), leaf clusters and bare-twig silhouettes (deciduous).
Krummholz is a growth form, not a species: its three variants are a mat, a flag tree and a cushion, and
they reach downwind toward Blender -Y, which is the prefab's local +Z in Unity (see build_krummholz).
With --render it also writes review images.

Mesh data the tree shader reads (see README.md):
  Color (vertex)  R trunk sway weight, G branch flex, B per-branch phase, A leaf/needle flutter
  UV0             texture coordinates
  UV1 "Data"      x = snow mask (0..1), y = seasonal flag (1 = leaf that drops, 0.5 = leaf kept dry
                  through winter, 0 = permanent)
  UV2 "Season"    x = per-card random (0..1): the order leaves come out, turn and fall, and where snow
                  clumps on a card (every card has one)
                  y = height in the crown (0 = crown base, 1 = top)
  Submeshes       0 bark, 1 foliage or leaves, 2 bare twigs (deciduous), 3 winter-kept leaves (beech)
"""
import json
import math
import os
import random
import sys
import zlib

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import textures  # noqa: E402

UP = Vector((0.0, 0.0, 1.0))
GOLDEN = math.radians(137.508)
TEX = 512

# Detail per LOD. Conifer LOD1 and LOD2 are built from branch-cluster cards ("cluster": cards per branch):
# a whole branch of fronds on one card, so mid-distance crowns keep their foliage at a fraction of the
# triangles (the first version thinned the sprays instead and kept 22-49% of the crown: tree realism
# review). "internodal" keeps the short branches between whorls.
# "flare" lists the root-flare rings above the ground (fractions of the flare height, see trunk_rings).
LODS = [
    {"sides": 12, "branchSides": 4, "segments": 4, "spacing": 1.0, "cards": 1.0, "card": 1.0, "level2": 1.0, "internodal": True,
     "flare": [0.35, 1.0, 2.2]},
    {"sides": 6, "branchSides": 3, "segments": 3, "spacing": 1.0, "cards": 0.45, "card": 1.75, "level2": 0.34, "cluster": 2, "internodal": True,
     "flare": [1.0]},
    {"sides": 5, "branchSides": 0, "segments": 2, "spacing": 1.5, "cards": 0.0, "card": 1.0, "level2": 0.0, "cluster": 1, "internodal": False,
     "flare": []},
]

# Trunks start this far below the ground so they meet it on steep slopes too (a trunk ending 0.3 m down
# showed its cut end on the downhill side of 30-degree slopes: tree realism review).
BURIED = 1.0

BARK, FOLIAGE, TWIGS, KEPT = 0, 1, 2, 3

# Performance budgets per tree (triangles), enforced: the build fails if any variant exceeds them.
# Distances are the planned LOD switch points; beyond LOD2 an impostor (2 triangles) takes over.
# A 5 km site holds ~650,000 trees, so these, not the frame budget alone, keep the forest affordable.
BUDGET = [
    {"lod": "LOD0", "until_m": 30, "max_tris": 10000},
    {"lod": "LOD1", "until_m": 80, "max_tris": 2500},
    {"lod": "LOD2", "until_m": 150, "max_tris": 500},
]


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


class MeshBuilder:
    """Collects vertices, faces and the per-vertex / per-corner data the tree shader needs."""

    def __init__(self):
        self.verts, self.wind, self.faces, self.mats, self.uv0, self.data, self.season = [], [], [], [], [], [], []
        # Forest-grown broadleaf crowns (task 4.27): the allowed radius at a height. Every card is held inside it.
        # None (conifers, krummholz) leaves cards exactly as given.
        self.envelope = None
        self.dbh = 0.0

    def fit_card(self, base, d, s, length, width):
        """Pulls a card's base inside the envelope and shrinks the card until its corners are inside too."""
        r = math.hypot(base.x, base.y)
        limit = self.envelope(base.z) * 0.92
        if r > limit and r > 1e-6:
            base = Vector((base.x * limit / r, base.y * limit / r, base.z))
        for _ in range(12):
            corners = (base - s * width / 2, base + d * length - s * width / 2, base + d * length + s * width / 2, base + s * width / 2)
            if all(math.hypot(p.x, p.y) <= self.envelope(p.z) for p in corners) or length < 0.15:
                break
            length *= 0.82
            width *= 0.88
        return base, length, width

    def card_radii(self):
        """Horizontal distance from the trunk of every alpha-card corner (foliage, leaves, twigs)."""
        used = {i for f, m in zip(self.faces, self.mats) if m != BARK for i in f}
        return sorted(math.hypot(self.verts[i][0], self.verts[i][1]) for i in used)

    def digest(self):
        """A hash of everything the mesh carries: positions, wind, faces, materials and every UV set."""
        import hashlib
        h = hashlib.sha256()
        for part in (self.verts, self.wind, self.faces, self.mats, self.uv0, self.data, self.season):
            h.update(repr(part).encode())
        return h.hexdigest()[:16]

    def vert(self, p, wind):
        self.verts.append(tuple(p))
        self.wind.append(wind)
        return len(self.verts) - 1

    def normal_z(self, idx):
        pts = [Vector(self.verts[i]) for i in idx]
        n = Vector((0, 0, 0))
        for i in range(len(pts)):  # Newell normal
            a, b = pts[i], pts[(i + 1) % len(pts)]
            n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
        return n.normalized().z if n.length > 1e-12 else 0.0

    def face(self, idx, uvs, mat, snow, flag=0.0, season=(0.0, 0.0)):
        self.faces.append(tuple(idx))
        self.mats.append(mat)
        self.uv0.extend(uvs)
        self.data.extend([(snow, flag)] * len(idx))
        self.season.extend([season] * len(idx))

    def tube(self, pts, radii, sides, winds, snow_scale=0.6, v_scale=1.0, flare=None):
        """A tapered bark tube along pts; closes to a point when the last radius is 0. flare = (amount per
        ring, lobes, phase) swells rings into buttress roots: widest on the lobes, never narrower."""
        if sides < 3:
            return
        rings, frame, length = [], None, 0.0
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if frame is None:
                side = t.cross(UP if abs(t.z) < 0.99 else Vector((1, 0, 0))).normalized()
            else:
                side = (frame - t * frame.dot(t)).normalized()
            frame = side
            fwd = t.cross(side).normalized()
            if i > 0:
                length += (p - pts[i - 1]).length
            if radii[i] <= 1e-6:
                ring = [self.vert(p, winds[i])] * sides
            else:
                ring = []
                for k in range(sides):
                    a = 2 * math.pi * k / sides
                    r = radii[i]
                    if flare and flare[0][i] > 0:
                        amount, lobes, phase = flare[0][i], flare[1], flare[2]
                        r *= 1 + amount * (0.45 + 0.55 * max(0.0, math.cos(lobes * a + phase)) ** 2)
                    ring.append(self.vert(p + (side * math.cos(a) + fwd * math.sin(a)) * r, winds[i]))
            rings.append((ring, length))
        circ = 2 * math.pi * max(radii[0], 0.02)
        for i in range(len(rings) - 1):
            (r0, l0), (r1, l1) = rings[i], rings[i + 1]
            for k in range(sides):
                k1 = (k + 1) % sides
                u0, u1, v0, v1 = k / sides, (k + 1) / sides, l0 / circ * v_scale, l1 / circ * v_scale
                idx = [r0[k], r0[k1], r1[k]] if r1[k] == r1[k1] else [r0[k], r0[k1], r1[k1], r1[k]]
                uvs = [(u0, v0), (u1, v0), (u0, v1)] if len(idx) == 3 else [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
                self.face(idx, uvs, BARK, smoothstep(0.2, 0.8, self.normal_z(idx)) * snow_scale)

    def card(self, base, direction, side, length, width, winds, mat, flag=0.0, snow_scale=1.0, season=(0.0, 0.0)):
        """An alpha-textured card: u runs from base along direction, v across side (centred). Cards always show
        the whole texture: the game's snow pattern (SnowPattern) expects the branch line at v = 0.5."""
        d, s = direction.normalized(), side.normalized()
        if d.cross(s).z < 0:  # keep the textured face up so snow lands on it
            s = -s
        if self.envelope is not None:
            base, length, width = self.fit_card(base, d, s, length, width)
        a = base - s * width / 2
        b = base + d * length - s * width / 2
        c = base + d * length + s * width / 2
        e = base + s * width / 2
        w0, w1 = winds
        idx = [self.vert(a, w0), self.vert(b, w1), self.vert(c, w1), self.vert(e, w0)]
        snow = smoothstep(0.1, 0.7, self.normal_z(idx)) * snow_scale
        if season == (0.0, 0.0):
            # Cards without a season order still get their own random (snow clumps): a golden-ratio
            # sequence over the card count, so the tree's random stream (its shape) is unchanged.
            season = ((len(self.faces) * 0.6180339887) % 1.0, 0.0)
        self.face(idx, [(0, 0), (1, 0), (1, 1), (0, 1)], mat, snow, flag, season)

    def curved_card(self, base, direction, side, length, width, winds, mat, flag=0.0, snow_scale=1.0,
                    season=(0.0, 0.0), arch=0.14, cup=0.09, segs_u=2):
        """A longitudinally arched 3D bough card (4 tris at segs_u=2) keeping FULL v=(0..1) on every quad
        so SnowPattern works identically and upperHalfCardShare stays strictly 0.000!"""
        d, s = direction.normalized(), side.normalized()
        if d.cross(s).z < 0:
            s = -s
        if self.envelope is not None:
            base, length, width = self.fit_card(base, d, s, length, width)
        nrm = d.cross(s).normalized()
        w0, w1 = winds
        if season == (0.0, 0.0):
            season = ((len(self.faces) * 0.6180339887) % 1.0, 0.0)
        rows = []
        for iu in range(segs_u + 1):
            u = iu / segs_u
            w_u = tuple(lerp(a, b, u) for a, b in zip(w0, w1))
            # Smooth upward swell mid-bough, gentle natural droop toward tip (cup lifts center slightly relative to edges).
            lift = math.sin(u * math.pi) * length * arch - (u * u) * length * (arch * 0.55)
            edge_drop = -math.sin(u * math.pi) * width * cup * 0.45
            spine_p = base + d * (u * length) + nrm * lift
            p_l = spine_p - s * (width * 0.5) + nrm * edge_drop
            p_r = spine_p + s * (width * 0.5) + nrm * edge_drop
            rows.append(((self.vert(p_l, w_u), (u, 0.0)), (self.vert(p_r, w_u), (u, 1.0))))
        for iu in range(segs_u):
            v00, uv00 = rows[iu][0]
            v10, uv10 = rows[iu + 1][0]
            v11, uv11 = rows[iu + 1][1]
            v01, uv01 = rows[iu][1]
            idx = [v00, v10, v11, v01]
            snow = smoothstep(0.1, 0.7, self.normal_z(idx)) * snow_scale
            self.face(idx, [uv00, uv10, uv11, uv01], mat, snow, flag, season)

    def to_object(self, name, materials):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.update()
        for m in materials:
            mesh.materials.append(m)
        mesh.polygons.foreach_set("material_index", self.mats)
        mesh.polygons.foreach_set("use_smooth", [True] * len(self.faces))
        uv = mesh.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", [c for p in self.uv0 for c in p])
        data = mesh.uv_layers.new(name="Data")
        data.data.foreach_set("uv", [c for p in self.data for c in p])
        season = mesh.uv_layers.new(name="Season")
        season.data.foreach_set("uv", [c for p in self.season for c in p])
        mesh.uv_layers.active_index = 0
        col = mesh.color_attributes.new(name="Wind", type="FLOAT_COLOR", domain="POINT")
        col.data.foreach_set("color", [c for w in self.wind for c in w])
        mesh.color_attributes.active_color_name = "Wind"
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def trunk_rings(sp, lod, height, trunk_r, above, seed_key):
    """Ring heights for a trunk and its root flare: one ring BURIED underground, then (if the LOD has
    flare rings) one at the ground and the flare rings, then the trunk's own rings (`above`: heights) clear
    of the flare. Returns (heights, flare amount per ring, (lobes, phase)). The flare swells the base into
    3-5 buttress lobes and fades over roughly three trunk radii (tree realism review: trunks met the
    ground as uniform pipes). LOD2 has no flare rings: its buried ring alone tapers into the trunk."""
    frng = random.Random(zlib.crc32(seed_key.encode()))   # its own stream, so branches are unchanged
    flare_h = max(0.4, 3.0 * trunk_r)
    amount = sp.get("flare", 0.6 if sp["form"] == "conifer" else 0.45) * frng.uniform(0.8, 1.2)
    low = [-BURIED] + ([0.0] + [flare_h * f for f in lod["flare"]] if lod["flare"] else [])
    clear = (low[-1] + 0.3) if lod["flare"] else 0.3
    zs = low + [z for z in above if z > clear]
    amounts = [amount * math.exp(-max(z, 0.0) / flare_h) if z <= low[-1] + 1e-6 else 0.0 for z in zs]
    return zs, amounts, (frng.randint(3, 5), frng.uniform(0, 2 * math.pi))


def horizontal_side(direction, roll):
    """A card's across-vector: horizontal and perpendicular to direction, rolled about it."""
    d = direction.normalized()
    s = d.cross(UP)
    s = s.normalized() if s.length > 1e-6 else Vector((1, 0, 0))
    n = s.cross(d).normalized()
    return s * math.cos(roll) + n * math.sin(roll)


# ---------------------------------------------------------------------------------------------
# Conifers: whorled branches dressed with needle-spray cards.

def conifer_branch(b, sp, rng, lod, base, d, length, elev, h, reach, parity, sway, trunk_r, floor=None, flex=1.0):
    """One conifer branch from base along the horizontal direction d, rising at elev (radians) and drooping
    by the species' droop: a bark tube dressed with needle sprays (LOD0), or one or two branch-cluster cards
    (LOD1-2). h is the height in the crown (0-1); reach is 1 for a whorl branch and less for an internodal
    one; parity alternates LOD2's cluster roll; floor keeps the branch above that height (krummholz); flex
    scales the branch-flex wind weight (G), since the shader bobs branch tips by a fixed distance."""
    phase = rng.random()
    segs = lod["segments"]
    pts = [base + d * length * (s / segs) + Vector((0, 0, math.tan(elev) * length * s / segs - sp["droop"] * length * (s / segs) ** 2))
           for s in range(segs + 1)]
    if floor is not None:
        for p in pts:
            p.z = max(p.z, floor)
    spray_len, spray_w = sp["spray"]

    def branch_point(t, pts=pts, segs=segs):
        f = t * segs
        i = min(int(f), segs - 1)
        return pts[i].lerp(pts[i + 1], f - i)

    def branch_tangent(t):
        return (branch_point(min(1, t + 0.02)) - branch_point(max(0, t - 0.02))).normalized()

    winds = [(sway(p.z), s / segs * flex, phase, 0.0) for s, p in enumerate(pts)]
    if lod.get("cluster"):
        # Mid-distance LODs: the branch as one or two branch-cluster cards (no branch tube: the
        # cluster hides it). A flat card along the branch, and on LOD1 a second one rolled up or
        # down so the crown stays full from the side.
        tan = branch_tangent(0.5)
        lo, hi, extra = sp.get("clusterSpan", (1.1, 3.2, 0.9))
        span = min(hi, max(lo, 0.55 * length + extra)) * (0.8 if reach < 1.0 else 1.0)
        if "top" in sp:
            # Near the top only: short top branches get narrow clusters, so the top stays pointed.
            span *= lerp(1.0, min(1.0, max(0.3, length / 1.5)), smoothstep(0.8, 0.97, h))
        # LOD2 has one card per branch: alternate a strong roll so the crown isn't edge-on from the side.
        roll = rng.uniform(-0.25, 0.25) + (0.0 if lod["cluster"] >= 2 else (0.6 if parity else -0.6))
        ends = [(sway(base.z), 0.0, phase, 0.4), (sway(pts[-1].z), 1.0 * flex, phase, 1.0)]
        sn_top = 0.92 if sp.get("style") == "t3" else 0.4
        sn_side = 0.35 if sp.get("style") == "t3" else 0.25
        b.card(base, tan, horizontal_side(tan, roll), length * 1.08, span, ends, FOLIAGE, snow_scale=sn_top)
        if lod["cluster"] >= 2 and reach == 1.0:
            # clusterRoll: the second card's roll (white pine: flatter, as its horizontal plumes are thin from the side).
            b.card(base + tan * length * 0.08, tan, horizontal_side(tan, roll + rng.choice((-1, 1)) * sp.get("clusterRoll", 1.15)), length * 0.95,
                   span * 0.8,
                   ends, FOLIAGE, snow_scale=sn_side)
        return
    if lod["branchSides"] and reach == 1.0:
        # Conifer branches are mostly hidden by their sprays: a 3-sided tube through every
        # other point is enough (internodal branches get none).
        r0 = max(0.015, trunk_r * 0.22 * (1 - h * 0.6))
        keep = list(range(0, segs + 1, 2)) if segs > 2 else list(range(segs + 1))
        b.tube([pts[i] for i in keep], [r0 * (1 - i / segs * 0.85) for i in keep], 3, [winds[i] for i in keep], snow_scale=0.4)

    if lod["cards"] == 0:
        # LOD2: two broad crossed spray cards per branch keep the silhouette.
        tan = branch_tangent(0.5)
        for roll in (0.0, 0.9):
            b.card(base, tan, horizontal_side(tan, roll), length * 1.05, length * 0.75,
                   [(sway(base.z), 0.0, phase, 0.4), (sway(pts[-1].z), 1.0, phase, 1.0)], FOLIAGE)
        return

    # Sprays along the branch, alternating sides, plus one at the tip.
    n_sprays = max(2, int(length * sp["spraysPerMetre"] * sp.get("sprayDensity", 1.2) * lod["cards"]))
    size = lod["card"]
    start = sp.get("tuftStart", 0.55) if sp.get("tufts") else 0.12   # pines: foliage toward the branch end
    for i in range(n_sprays):
        t = lerp(start, 0.95, (i + rng.random() * 0.5) / n_sprays)
        p = branch_point(t)
        tan = branch_tangent(t)
        side = 1 if i % 2 else -1
        lat = tan.cross(UP)
        lat = lat.normalized() if lat.length > 1e-6 else Vector((1, 0, 0))
        a = math.radians(rng.uniform(25, 55)) * side
        dirn = (tan * math.cos(a) + lat * math.sin(a)).normalized()
        dirn.z -= sp["droop"] * 0.3
        if "sprayLift" in sp:
            dirn.z += sp["sprayLift"]   # upturned sprays (noble fir: stiff, level branches, tips turned up)
        ln = spray_len * 1.5 * size * (1 - 0.3 * t) * rng.uniform(0.85, 1.15)
        wd = spray_w * 1.6 * size * (1 - 0.25 * t)
        if "top" in sp:
            # Near the top only, shoots are no longer than their branch, so the crown closes smoothly to the tip.
            short = lerp(1.0, min(1.0, max(0.12, length / (spray_len * 1.5))), smoothstep(0.8, 0.97, h))
            ln, wd = ln * short, wd * short
        roll = rng.uniform(-0.42, 0.42) if sp.get("style") == "t3" else rng.uniform(-0.6, 0.6)
        wn = [(sway(p.z), t * flex, phase, 0.5), (sway(p.z), min(1.0, t + 0.2) * flex, phase, 1.0)]
        sn_main = 0.95 if sp.get("style") == "t3" else 0.38
        sn_cross = 0.32 if sp.get("style") == "t3" else 0.25
        if sp.get("style") == "t3" and lod["cards"] >= 1.0:
            # Curved 3D arched bough on LOD0 kills flat-plane feel up close!
            b.curved_card(p, dirn, horizontal_side(dirn, roll), ln, wd, wn, FOLIAGE, snow_scale=sn_main, arch=0.14, cup=0.10, segs_u=2)
        else:
            b.card(p, dirn, horizontal_side(dirn, roll), ln, wd, wn, FOLIAGE, snow_scale=sn_main)
        if sp.get("crossed") or sp.get("tufts"):
            # crossRoll: how far the crossed card is rolled (white pine: less, so its plumes hold snow from above).
            b.card(p, dirn, horizontal_side(dirn, roll + sp.get("crossRoll", 1.4)), ln * 0.9, wd * 0.9, wn, FOLIAGE, snow_scale=sn_cross)
        elif lod["cards"] >= 1.0 and i % 2 == 0:
            # A tilted second spray every other station gives flat sprays volume from the side.
            b.card(p, dirn, horizontal_side(dirn, roll + rng.choice((-1, 1)) * 1.1), ln * 0.75, wd * 0.8, wn, FOLIAGE, snow_scale=sn_cross)
    tip = pts[-1]
    tan = branch_tangent(0.97)
    if "top" in sp:
        short = lerp(1.0, min(1.0, max(0.12, length / (spray_len * 1.5))), smoothstep(0.8, 0.97, h))
        b.card(tip - tan * spray_len * 0.3 * short, tan, horizontal_side(tan, 0.0), spray_len * size * short, spray_w * size * short,
               [(sway(tip.z), 0.9 * flex, phase, 0.8), (sway(tip.z), 1.0 * flex, phase, 1.0)], FOLIAGE)
        return
    b.card(tip - tan * spray_len * 0.3, tan, horizontal_side(tan, 0.0), spray_len * size, spray_w * size,
           [(sway(tip.z), 0.9 * flex, phase, 0.8), (sway(tip.z), 1.0 * flex, phase, 1.0)], FOLIAGE)


def build_conifer(sp, rng, lod, height):
    b = MeshBuilder()
    trunk_r = sp["trunkRadius"] * height
    phase_trunk = rng.random()
    nod = math.radians(sp["nod"] * rng.uniform(0.7, 1.1))
    nod_dir = rng.uniform(0, 2 * math.pi)
    lean = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * 0.01
    # The nodding leader bends over the top nod_span of the trunk, nod_reach x height sideways at most
    # (hemlocks; western hemlock's leader droops further and over a longer stretch).
    nod_from, nod_span, nod_reach = sp.get("nodShape", (0.92, 0.08, 0.05))

    def trunk_point(h):
        p = Vector((0, 0, h * height)) + lean * h * height
        if nod > 0 and h > nod_from:
            s = (h - nod_from) / nod_span
            bend = nod * s * s
            p += Vector((math.cos(nod_dir), math.sin(nod_dir), 0)) * math.sin(bend) * nod_reach * height * s
            p.z -= (1 - math.cos(bend)) * nod_reach * height * s
        return p

    def sway(z):
        return min(1.0, max(0.0, z / height)) ** 2

    n = 12
    zs, amounts, (lobes, lobe_phase) = trunk_rings(sp, lod, height, trunk_r, [height * i / n for i in range(1, n + 1)],
                                                  f"{sp['id']}:{height:.4f}")
    tpts = [trunk_point(z / height) for z in zs]
    b.tube(tpts, [trunk_r * max(0.0, 1 - max(z, 0.0) / height) ** 1.1 + (0.012 if z < height - 1e-6 else 0) for z in zs], lod["sides"],
           [(sway(p.z), 0.0, phase_trunk, 0.0) for p in tpts], snow_scale=0.3, flare=(amounts, lobes, lobe_phase))

    crown_base = sp["crownBase"] * height
    r_max = sp["crownRadius"] * height * rng.uniform(0.9, 1.1)
    exponent, age = sp["crownExponent"], 0.0
    if "roundTop" in sp:
        # Old trees round off at the top (noble fir): the taller the variant, the more domed its crown.
        age = smoothstep(0.3, 1.0, (height - sp["height"][0]) / (sp["height"][1] - sp["height"][0]))
        exponent = lerp(exponent, sp["roundTop"], age)

    def crown_radius(z):
        h = (z - crown_base) / (height - crown_base)
        r = r_max * max(0.0, 1 - h) ** exponent * (0.6 + 0.4 * smoothstep(0.0, 0.08, h))
        if "lowerTaper" in sp:
            # The lower crown pulls in (eastern white pine: shaded-out lower limbs), so it's widest higher up.
            r *= 1 - sp["lowerTaper"] * (1 - smoothstep(0.0, 0.45, h))
        return r

    spacing = sp["whorlSpacing"] * lod["spacing"]
    z, k = crown_base, 0
    lo, hi = sp["branchesPerWhorl"]
    # top: how the tree ends (see "The top" below). Without it, the original leader of upright cards.
    top_style = sp.get("top")
    top_z = height - sp.get("topGap", max(0.8, 0.05 * height))
    # Main whorls, plus shorter internodal branches halfway between them (real firs and spruces
    # carry both), so the crown has no see-through gaps between tiers.
    tiers = []
    while z < top_z:
        tiers.append((z, rng.randint(lo, hi), 1.0))
        if lod.get("internodal") and sp.get("internodal", True):
            tiers.append((z + spacing * 0.5, max(2, (lo + hi) // 3), 0.7))
        z += spacing * rng.uniform(0.85, 1.15)
    for z, count, reach in tiers:
        if z >= top_z:
            continue
        h = (z - crown_base) / (height - crown_base)
        for j in range(count):
            if rng.random() < sp.get("skip", 0.08):   # a missing limb (white pine: often, so the crown is open)
                continue
            az = k * GOLDEN + j * 2 * math.pi / count + rng.uniform(-0.25, 0.25) + (0.0 if reach == 1.0 else math.pi / count)
            length = max(0.35 if top_style is None else lerp(0.35, 0.08, smoothstep(0.85, 1.0, h)), crown_radius(z) * rng.uniform(*sp.get("limbJitter", (0.85, 1.1))) * reach)
            if sp.get("style") == "t3":
                # Sculpted bough-tier rhythm so conifers read as layered snow shelves rather than stiff cones.
                length *= 0.92 + 0.14 * math.sin(k * 1.35 + h * 9.0)
            elev = math.radians(lerp(sp["branchElevation"][1], sp["branchElevation"][0], h))
            if top_style is not None:
                elev += math.radians(sp.get("topUpsweep", 20.0)) * smoothstep(0.75, 1.0, h)   # the top whorls turn up
            conifer_branch(b, sp, rng, lod, trunk_point(z / height), Vector((math.cos(az), math.sin(az), 0)), length, elev, h, reach,
                           (k + j) % 2, sway, trunk_r)
        k += 1

    # Soft inner crown shadow fill on T3 conifers (closes see-through center trunk gaps cheaply!).
    if sp.get("style") == "t3" and lod["cards"] >= 1.0:
        spray_len, spray_w = sp["spray"]
        z_in = crown_base + 0.35
        ki = 0
        while z_in < top_z:
            hi_rel = (z_in - crown_base) / max(1.0, height - crown_base)
            if hi_rel >= 0.80:
                break
            r_in = max(0.55, crown_radius(z_in) * 0.62)
            p_tr = trunk_point(z_in / height)
            for j in range(2):
                az = ki * GOLDEN + j * math.pi + 0.35
                d_in = Vector((math.cos(az), math.sin(az), -0.18)).normalized()
                b.card(p_tr + d_in * 0.04, d_in, horizontal_side(d_in, 0.42 if j == 0 else -0.42),
                       r_in, max(0.45, spray_w * 1.45 * (1.0 - 0.35 * hi_rel)),
                       [(sway(z_in), 0.05, phase_trunk, 0.2), (sway(z_in), 0.45, phase_trunk, 0.5)],
                       FOLIAGE, snow_scale=0.48)
            z_in += spacing * 2.4
            ki += 1

    if top_style is not None:
        # The top (task 09 phase 2 audit). The original leader, upright cards, read as dark, snowless fins standing up
        # to 2 m above the crown. The owner asked for "a normal pointed top that doesn't instantly become pointed": the
        # crown closes gradually to the tip. So top branches may be short and their shoots no longer than they are
        # (conifer_branch), and the last stretch of trunk carries a short leader needled all round: small sprays
        # spiralling up it, angled up so they hold snow, each ending on a cone that closes at the tip, then a small bud.
        spray_len, spray_w = sp["spray"]
        last = max([z for z, _, _ in tiers if z < top_z] or [crown_base])
        z0 = min(last + 0.05, height - 0.4)
        n = sp.get("topSprays", 6)
        n = n if lod["cards"] >= 1.0 else (max(3, (n + 1) // 2) if lod["cards"] else 2)
        grow = 1.0 if lod["cards"] >= 1.0 else 1.4   # LOD1-2 draw branch-cluster textures: larger cards
        cone = 1.4 * crown_radius(z0) + 0.1           # the foliage's radius where the leader starts; 0 at the tip
        span = max(0.1, height - z0)
        for i in range(n):
            t = (i + 0.5) / n
            z = lerp(z0, height - 0.3, t)
            p = trunk_point(z / height)
            az = (k + i) * GOLDEN
            rise = math.radians(lerp(45.0, 75.0, t))
            d = (Vector((math.cos(az), math.sin(az), 0)) * math.cos(rise) + UP * math.sin(rise)).normalized()
            # The spray's tip lies on the cone: ln cos(rise) = cone (1 - (z - z0 + ln sin(rise)) / span).
            ln = cone * (1 - (z - z0) / span) / (math.cos(rise) + math.sin(rise) * cone / span)
            ln = max(0.15, min(spray_len * 1.1, ln)) * grow
            b.card(p, d, horizontal_side(d, 0.0), ln, ln * spray_w / spray_len,
                   [(sway(p.z), 0.2, phase_trunk, 0.6), (sway(p.z), 0.6, phase_trunk, 1.0)], FOLIAGE, snow_scale=0.5)
        tip = trunk_point((height - 0.45) / height)
        up = (trunk_point(1.0) - tip).normalized()
        for i in range(2 if lod["cards"] >= 1.0 else 1):
            b.card(tip, up, horizontal_side(up, i * math.pi / 2), 0.45, spray_w * 0.35,
                   [(sway(tip.z), 0.3, phase_trunk, 0.6), (1.0, 0.4, phase_trunk, 1.0)], FOLIAGE, snow_scale=0.3)
        return b

    # Leader: upright sprays to the tip so the top is never bare.
    spray_w = sp["spray"][1]
    if sp.get("leaderCurve"):
        # A drooping leader (western hemlock): crossed sprays follow the bent trunk in short steps.
        h0 = (top_z - 0.3) / height
        steps = 4
        for s in range(steps):
            p0, p1 = trunk_point(lerp(h0, 1.0, s / steps)), trunk_point(lerp(h0, 1.0, (s + 1) / steps))
            seg = p1 - p0
            for i in range(3 if lod["cards"] else 2):
                b.card(p0, seg, horizontal_side(seg, i * math.pi / 3), seg.length + 0.25, spray_w * (0.9 - 0.25 * s / steps),
                       [(sway(p0.z), 0.3 * s / steps, phase_trunk, 0.6), (1.0, 0.3 * (s + 1) / steps, phase_trunk, 1.0)], FOLIAGE,
                       snow_scale=0.6)
        return b
    base = trunk_point((top_z - 0.3) / height)
    up = (trunk_point(1.0) - base).normalized()
    leader = 0.4 if "roundTop" not in sp else 0.4 * (1 - age)   # an old, round-topped crown has no spire
    for i in range(3 if lod["cards"] else 2):
        a = i * 2 * math.pi / 3
        b.card(base, up, Vector((math.cos(a), math.sin(a), 0)), (trunk_point(1.0) - base).length + leader, spray_w * 0.9,
               [(sway(base.z), 0.0, phase_trunk, 0.6), (1.0, 0.3, phase_trunk, 1.0)], FOLIAGE, snow_scale=0.6)
    return b


# ---------------------------------------------------------------------------------------------
# Krummholz: stunted, wind-shaped conifers just below the treeline.

# Downwind, and across the wind, in Blender. The FBX export (axis_forward -Z, axis_up Y,
# bake_space_transform) and Unity's import turn Blender (x, y, z) into Unity (-x, z, -y), the mapping
# the lift pipeline measured (tools/assets/lifts/liftkit/frame.py). So Blender -Y is the prefab's local
# +Z, which the placement code turns to face downwind (ENE, away from the game's WSW wind).
DOWNWIND = Vector((0.0, -1.0, 0.0))
ACROSS = Vector((1.0, 0.0, 0.0))


def build_krummholz(sp, rng, lod, height, form):
    """Krummholz in one of three shapes (form["shape"]), each reaching downwind (DOWNWIND):
      mat      a low, dense teardrop on the ground: a flat top at the snow surface that slopes down to a
               long downwind tail, and a short, steep upwind face with dead stubs
      flag     a stem with branches only on its downwind side, a bare, wind-blasted stretch just above the
               snow, a dense skirt at its foot and a dead spike at the top
      cushion  a rounded dome, a little longer downwind than upwind
    form["reach"] is the branch length at the foot of the foliage (downwind, across the wind, upwind),
    form["stem"] the stem's (radius, length as a share of the height, lean downwind in degrees) and
    form["sway"] scales the trunk-sway and branch-flex wind weights (R and G): krummholz is stiff, a mat most of
    all, and the shader moves branch tips by a fixed distance (12 cm at G = 1), a sixth of a mat's height."""
    b = MeshBuilder()
    shape = form["shape"]
    stem_r, stem_share, stem_lean = form["stem"]
    lean = math.tan(math.radians(stem_lean))
    rd, rs, ru = form["reach"]
    phase_stem = rng.random()
    flex = form["sway"]

    def sway(z):
        return min(1.0, max(0.0, z / height)) ** 2 * form["sway"]

    def toward(phi):
        """The horizontal direction phi radians round from downwind."""
        return (DOWNWIND * math.cos(phi) + ACROSS * math.sin(phi)).normalized()

    def stem_point(z):
        return Vector((0.0, 0.0, z)) + DOWNWIND * lean * max(0.0, z)

    stem_top = height * stem_share
    # Only the flare rings that fit in the lower half of a short stem.
    flare = [f for f in lod["flare"] if f * max(0.4, 3.0 * stem_r) < 0.5 * stem_top]
    zs, amounts, (lobes, lobe_phase) = trunk_rings(sp, dict(lod, flare=flare), stem_top, stem_r, [stem_top * i / 6 for i in range(1, 7)],
                                                  f"{sp['id']}:{height:.4f}")
    spts = [stem_point(z) for z in zs]
    b.tube(spts, [stem_r * max(0.0, 1 - max(z, 0.0) / stem_top) ** 0.8 + (0.006 if z < stem_top - 1e-6 else 0) for z in zs],
           max(5, lod["sides"] - 4), [(sway(p.z), 0.0, phase_stem, 0.0) for p in spts], snow_scale=0.3, flare=(amounts, lobes, lobe_phase))

    def reach(t, phi):
        """Branch length at height t (0-1) in the skirt, phi radians round from downwind."""
        if shape == "cushion":
            fd = fs = fu = max(0.0, 1 - t ** 2.2) ** 0.5
        else:
            # A flat top at the snow surface, sloping down to the downwind tail; a steep upwind face.
            fd, fs, fu = 1 - 0.6 * t * t, 1 - 0.5 * t * t, 1 - 0.4 * t
        side = rs * fs
        c = math.cos(phi)
        return side + (rd * fd - side) * max(0.0, c) ** 1.5 + (ru * fu - side) * max(0.0, -c) ** 1.5

    def dead_stub(z, phi, length):
        """A bare, wind-killed stub on the upwind side (LOD0 and LOD1)."""
        if not lod["branchSides"]:
            return
        base = stem_point(z)
        d = (toward(phi) + UP * 0.25).normalized()
        pts = [base, base + d * length * 0.5 + UP * 0.03, base + d * length]
        b.tube(pts, [0.018, 0.011, 0.0], 3, [(sway(p.z), s / 2 * flex, phase_stem, 0.0) for s, p in enumerate(pts)], snow_scale=0.4)

    # The skirt: tiers of branches all round the stem, long downwind and short upwind. It is the whole
    # mat or cushion; on a flag tree it is the dense foot that the snowpack shelters.
    skirt = height * 0.88 if shape != "flag" else form["skirt"]
    spacing = sp["whorlSpacing"] * lod["spacing"]
    lo, hi = sp["branchesPerWhorl"]
    z, k = 0.06, 0
    while z < skirt:
        t = z / skirt
        count = rng.randint(lo, hi)
        for j in range(count):
            u = (j + rng.random() * 0.6) / count
            phi = (k * GOLDEN + u * 2 * math.pi) % (2 * math.pi) - math.pi
            phi -= 0.3 * math.sin(phi)   # crowd the branches downwind, where they are longest
            if rng.random() < 0.08:
                continue
            length = max(0.25, reach(t, phi) * rng.uniform(0.85, 1.1))
            if abs(phi) > 2.4 and rng.random() < 0.45:
                dead_stub(z, phi, min(length, 0.4))
                continue
            if shape == "cushion":
                elev = math.radians(lerp(-6.0, 24.0, t * t))
            else:
                elev = math.radians(lerp(2.0, 8.0, t))
            conifer_branch(b, sp, rng, lod, stem_point(z), toward(phi), length, elev, t, 1.0, (k + j) % 2, sway, stem_r, floor=0.04,
                           flex=flex)
        z += spacing * rng.uniform(0.85, 1.15)
        k += 1

    if shape == "flag":
        # Above a bare, wind-blasted stretch just over the snow, branches grow only on the downwind side.
        z = skirt + 0.35
        flag_top = height - 0.3
        while z < flag_top:
            t = (z - skirt) / (flag_top - skirt)
            count = 2 if rng.random() < 0.6 or not lod["cards"] else 3
            for j in range(count):
                phi = max(-1.2, min(1.2, rng.gauss(0.0, 0.45)))
                length = form["flag"] * (0.55 + 0.45 * math.sin(math.pi * min(1.0, t * 1.1 + 0.1))) * (1 - 0.35 * t) * rng.uniform(0.8, 1.15)
                elev = math.radians(rng.uniform(-8.0, 6.0))
                conifer_branch(b, sp, rng, lod, stem_point(z), toward(phi), length, elev, 0.5 + 0.5 * t, 1.0, (k + j) % 2, sway, stem_r,
                               flex=flex)
            if rng.random() < 0.55:
                dead_stub(z + 0.05, math.pi + rng.uniform(-0.6, 0.6), rng.uniform(0.15, 0.4))
            z += spacing * 2.0 * rng.uniform(0.85, 1.15)
            k += 1
        # A small tuft just under the dead spike at the top, also downwind.
        for phi in (-0.3, 0.35):
            conifer_branch(b, sp, rng, lod, stem_point(flag_top), toward(phi), 0.5, math.radians(10.0), 1.0, 1.0, k % 2, sway, stem_r,
                           flex=flex)
    return b


# ---------------------------------------------------------------------------------------------
# Deciduous: a recursive branching skeleton with twig and leaf cards.

def crown_envelope(shape, h):
    """Relative crown radius at relative crown height h (0 at the crown base, 1 at the top)."""
    h = min(1.0, max(0.0, h))
    if shape == "narrow":
        return math.sin(math.pi * min(1.0, h * 0.95 + 0.05)) ** 0.8
    if shape == "oval":
        return math.sin(math.pi * min(1.0, h * 0.9 + 0.1)) ** 0.55
    if shape == "spreading":
        return (math.sin(math.pi * min(1.0, h * 0.8 + 0.2)) ** 0.4) * (1.1 - 0.3 * h)
    if shape == "irregular":
        return math.sin(math.pi * min(1.0, h * 0.9 + 0.1)) ** 0.6 * (0.85 + 0.15 * math.sin(h * 11))
    if shape in FOREST_SHAPES:
        # Forest-grown crowns (task 4.27): widest in the upper half, 1 at the widest, held in by neighbours below.
        peak, fullness, floor = FOREST_SHAPES[shape]
        t = 0.08 + 0.9 * h
        a, b = fullness * peak, fullness * (1 - peak)
        return max(floor * (1 - h), (t / peak) ** a * (max(0.0, 1 - t) / (1 - peak)) ** b)
    raise ValueError(shape)


# Forest-grown crown shapes: (relative height of the widest point, fullness (lower = fuller), floor at the base).
# column: aspen, birches, cherry; ovoid: maples, yellow birch; dome: broad rounded tycoon maple/beech/oak crowns.
FOREST_SHAPES = {"column": (0.55, 1.3, 0.3), "ovoid": (0.55, 1.0, 0.35), "dome": (0.52, 0.55, 0.52)}


def build_deciduous(sp, rng, lod, height):
    b = MeshBuilder()
    trunk_r = sp["trunkRadius"] * height
    crown_base = sp["crownBase"] * height
    r_crown = sp["crownRadius"] * height
    forest = sp.get("forest", False)

    def sway(z):
        return min(1.0, max(0.0, z / height)) ** 2

    def allowed_at(z):
        """The crown's radius at height z: the envelope branches are fitted to."""
        h = (z - crown_base) / max(1.0, height - crown_base)
        if forest:
            # Forest-grown (task 4.27): a hard envelope a little past the nominal crown, so leaves reach no further
            # than about 1.2 x it on any LOD.
            return r_crown * crown_envelope(sp["crownShape"], h) * 1.06 + 0.15
        return r_crown * crown_envelope(sp["crownShape"], h) + 0.3

    if forest:
        b.envelope = allowed_at

    def fit(tip):
        """How much to shorten a branch whose tip leaves the crown envelope."""
        allowed = allowed_at(tip.z) * (0.9 if forest else 1.0)
        d = math.hypot(tip.x, tip.y)
        return max(0.35 if not forest else 0.2, allowed / d) if d > allowed and d > 1e-3 else 1.0

    def shell(p):
        """How far out in the crown p is (0 at the trunk, 1 at the envelope)."""
        return math.hypot(p.x, p.y) / max(0.3, allowed_at(p.z))

    def curve(start, direction, length, upward, segs, crook=0.12):
        """A bending branch; crook is how far each segment turns at random (oak's limbs zigzag)."""
        pts = [start]
        d = direction.normalized()
        step = length / segs
        for _ in range(segs):
            d = (d + UP * upward * 0.35 + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.5, 0.5))) * crook).normalized()
            pts.append(pts[-1] + d * step)
        return pts

    crook = sp.get("crook", 0.12)

    def along(pts, t):
        f = t * (len(pts) - 1)
        i = min(int(f), len(pts) - 2)
        return pts[i].lerp(pts[i + 1], f - i), (pts[i + 1] - pts[i]).normalized()

    winter_crown = sp.get("winterCrown", False)

    def crown_twigs(pts, phase, count, t0=0.5):
        """winterCrown: twig cards at the end of a leader, so it ends in twigs, not a bare spike."""
        for i in range(count):
            p, tan = along(pts, lerp(t0, 1.0, (i + 0.5) / count))
            size = 0.8 * lod["card"]
            b.card(p - tan * size * 0.3, tan, horizontal_side(tan, 0.6 + 1.2 * i), 1.4 * size, 1.2 * size,
                   [(sway(p.z), 0.6, phase, 0.6), (sway(p.z), 1.0, phase, 1.0)], TWIGS, snow_scale=0.35)

    def dress(pts, phase):
        """Twig cards (winter) and leaf cards (summer and autumn) along a small branch."""
        branch_len = sum((pts[i + 1] - pts[i]).length for i in range(len(pts) - 1))
        if branch_len < 0.6:
            return  # crowded stubs near the top would pile cards into dark clumps
        scale = min(1.0, branch_len / 1.8)
        count = max(1, int(4 * lod["cards"] * scale + 0.5))
        if forest and lod["cards"] >= 1.0:
            # More twigs out at the crown's edge, where the leaves and the fine winter crown are.
            count = max(1, int(count * (0.8 + 0.7 * smoothstep(0.4, 0.9, shell(pts[-1]))) + 0.5))
        for i in range(count):
            p, tan = along(pts, lerp(0.35, 1.0, (i + rng.random() * 0.5) / count))
            a = rng.uniform(-0.9, 0.9)
            lat = tan.cross(UP)
            lat = lat.normalized() if lat.length > 1e-6 else Vector((1, 0, 0))
            dirn = (tan * math.cos(a) + lat * math.sin(a) + UP * (rng.uniform(-0.1, 0.4) + (0.25 if forest else 0.0))).normalized()
            size = lod["card"] * rng.uniform(0.9, 1.25) * (0.55 + 0.45 * scale)
            if forest:
                # Forest crowns: fuller leaves (a closed canopy from above); LOD1's fewer cards larger again, so it
                # keeps LOD0's cover (the denser forest LOD0 made it pop).
                size *= 1.12 if lod["cards"] >= 1.0 else 1.3
            if i % 2 == 0:
                if sp.get("style") == "t3":
                    tw = 0.92 if lod["cards"] >= 1.0 else 1.05   # keep winter twigs tucked cleanly inside summer leaf clusters
                else:
                    tw = 1.3 if winter_crown else 1.0   # winterCrown: larger twig cards carry the denser twig texture
                    if forest and lod["cards"] < 1.0:
                        tw *= 1.15   # forest LOD1: its fewer twig cards hold the bare crown's cover
                b.card(p, dirn, horizontal_side(dirn, rng.uniform(-0.8, 0.8)), 1.5 * size * tw, 1.2 * size * tw,
                       [(sway(p.z), 0.7, phase, 0.6), (sway(p.z), 1.0, phase, 1.0)], TWIGS, snow_scale=0.55 if sp.get("style") == "t3" else 0.35)
            # LOD1, and every LOD with winterCrown: one larger leaf card per twig (the same summer cover for fewer
            # cards; leaf cards are still drawn in winter, only hidden).
            leaves = 2 if lod["cards"] >= 1.0 and not winter_crown else 1
            for _ in range(leaves):
                if forest and lod["cards"] >= 1.0:
                    # A forest crown is a shell of leaves (T3 keeps a much lusher inner/mid crown: 0.78..1.0!).
                    top = (p.z - crown_base) / max(1.0, height - crown_base) > 0.80
                    keep_p = (0.78 + 0.22 * smoothstep(0.25, 0.70, shell(p))) if sp.get("style") == "t3" else (0.45 + 0.55 * smoothstep(0.3, 0.75, shell(p)))
                    if not top and rng.random() > keep_p:
                        continue
                ld = (dirn + Vector((rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(-0.2, 0.3)))).normalized()
                kept = "marcescent" in sp and p.z < crown_base + 0.45 * (height - crown_base) and rng.random() < sp.get("keptShare", 0.7)
                rel = min(1.0, max(0.0, (p.z - crown_base) / (height - crown_base)))
                scale_mul = 1.32 if (sp.get("style") == "t3" and lod["cards"] >= 1.0) else 1.15
                width_mul = 1.22 if (sp.get("style") == "t3" and lod["cards"] >= 1.0) else 1.05
                l_ln, l_wd = scale_mul * size * (2 / leaves) ** 0.5, width_mul * size * (2 / leaves) ** 0.5
                if sp.get("style") == "t3" and lod["cards"] >= 1.0:
                    b.curved_card(p, ld, horizontal_side(ld, rng.uniform(-0.6, 0.6)), l_ln, l_wd,
                                  [(sway(p.z), 0.8, phase, 1.0), (sway(p.z), 1.0, phase, 1.0)],
                                  KEPT if kept else FOLIAGE, flag=0.5 if kept else 1.0, snow_scale=0.0,
                                  season=(rng.random(), rel), arch=0.10, cup=0.14, segs_u=1)
                else:
                    b.card(p, ld, horizontal_side(ld, rng.uniform(-0.6, 0.6)), l_ln, l_wd,
                           [(sway(p.z), 0.8, phase, 1.0), (sway(p.z), 1.0, phase, 1.0)],
                           KEPT if kept else FOLIAGE, flag=0.5 if kept else 1.0, snow_scale=0.0, season=(rng.random(), rel))

    stems = rng.randint(*sp["stems"])
    for stem in range(stems):
        # Clumped stems (birch) lean apart a little.
        ring = Vector((math.cos(stem * 2.4), math.sin(stem * 2.4), 0))
        offset = Vector((0, 0, 0)) if stem == 0 else ring * 0.35
        lean = UP if stem == 0 else (ring * 0.18 + UP).normalized()
        s_height = height * (1.0 if stem == 0 else rng.uniform(0.8, 0.95))
        split = 0.55 if sp["leaders"] > 1 else 0.92
        if forest and sp["leaders"] > 1:
            if sp.get("style") == "t3":
                split = max(0.36, sp["crownBase"] + 0.08)  # T3 sculpted maple/broadleaf dome: limbs fork naturally
            else:
                split = max(split, sp["crownBase"] + 0.18)   # a forest tree's leaders fork above a long clear bole
        trunk = curve(offset - Vector((0, 0, 0.3)), lean, s_height * split + 0.3, 1.0, 8)
        tr = trunk_r * (1.0 if stem == 0 else 0.75)
        ph = rng.random()
        rings = range(0, 9, 1 if lod["cards"] else 2)  # LOD2: half the trunk rings
        zs, amounts, (lobes, lobe_phase) = trunk_rings(sp, lod, height, tr, [trunk[i].z for i in rings if i > 0],
                                                      f"{sp['id']}:{height:.4f}:{stem}")

        def trunk_at(z, trunk=trunk):
            """The point on the trunk polyline at height z (extended straight down below its base)."""
            if z <= trunk[0].z:
                return trunk[0] + (trunk[1] - trunk[0]).normalized() * ((z - trunk[0].z) / max(1e-3, (trunk[1] - trunk[0]).normalized().z))
            for i in range(len(trunk) - 1):
                if trunk[i + 1].z >= z:
                    return trunk[i].lerp(trunk[i + 1], (z - trunk[i].z) / max(1e-6, trunk[i + 1].z - trunk[i].z))
            return trunk[-1]

        span = trunk[-1].z - trunk[0].z
        if stem == 0:
            b.dbh = 2 * tr * (1 - 0.5 * min(1.0, max(0.0, (1.3 - trunk[0].z) / span)))   # trunk diameter at 1.3 m
        tube_pts = [trunk_at(z) for z in zs]
        b.tube(tube_pts, [tr * (1 - 0.5 * min(1.0, max(0.0, (z - trunk[0].z) / span))) for z in zs], lod["sides"],
               [(sway(p.z), 0.0, ph, 0.0) for p in tube_pts], snow_scale=0.2, v_scale=0.5, flare=(amounts, lobes, lobe_phase))

        if forest and stem == 0 and lod["branchSides"]:
            # Self-pruned limbs: a few short dead stubs on the clear bole below the crown.
            for k in range(rng.randint(2, 4)):
                z = rng.uniform(2.0, max(2.5, crown_base - 1.0))
                a = rng.uniform(0, 2 * math.pi)
                p0 = trunk_at(z)
                out = Vector((math.cos(a), math.sin(a), rng.uniform(-0.25, 0.15))).normalized()
                p1 = p0 + out * (tr * 0.8 + rng.uniform(0.2, 0.6))
                b.tube([p0, p1], [tr * 0.16, 0.012], 3, [(sway(p0.z), 0.0, ph, 0.0), (sway(p1.z), 0.1, ph, 0.0)], snow_scale=0.4)
            # A few live lower limbs below the crown (skipped when lowLimbs == 0 so no goofy orphan sprigs).
            if sp.get("lowLimbs", 0) > 0:
                for k in range(sp.get("lowLimbs", 0) + rng.randint(0, 1)):
                    z = rng.uniform(max(2.5, 0.6 * crown_base), crown_base - 0.3)
                    a = rng.uniform(0, 2 * math.pi)
                    ang = math.radians(rng.uniform(55, 75))
                    d = Vector((math.cos(a) * math.sin(ang), math.sin(a) * math.sin(ang), math.cos(ang)))
                    length = r_crown * rng.uniform(0.6, 0.9)
                    p0 = trunk_at(z)
                    pts = curve(p0, d, length, sp["upward"], 3, crook)
                    k_fit = fit(pts[-1])
                    if k_fit < 1:
                        pts = curve(p0, d, length * k_fit, sp["upward"], 3, crook)
                    phase = rng.random()
                    r0 = max(0.015, tr * 0.22)
                    b.tube(pts, [r0, r0 * 0.6, r0 * 0.3, 0.0], 3, [(sway(q.z), s3 / 3, phase, 0.2) for s3, q in enumerate(pts)])
                    dress(pts, phase)

        # Leaders continue the trunk (T3 always retains a central crown-filling leader to prevent V-cleft notches!).
        leaders = []
        n_lead = max(1, sp["leaders"]) + (1 if sp.get("style") == "t3" and sp["leaders"] > 1 else 0)
        for li in range(n_lead):
            if n_lead == 1:
                d = lean
            elif sp.get("style") == "t3" and li == 0:
                # Central ascending leader fills the upper dome smoothly (eliminates Rev 1 V-cleft!).
                a = rng.uniform(0, 2 * math.pi)
                d = (UP + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.06, 0.16)).normalized()
            else:
                k_out = (li - 1) if sp.get("style") == "t3" else li
                tot_out = (n_lead - 1) if sp.get("style") == "t3" else n_lead
                a = k_out * 2 * math.pi / max(1, tot_out) + rng.uniform(-0.35, 0.35)
                d = (UP + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.32, 0.54)).normalized()
            ln = s_height * (1 - split) * rng.uniform(0.9, 1.05) + (0 if sp["leaders"] == 1 else s_height * 0.05)
            if sp.get("style") == "t3" and li > 0:
                ln *= 0.90  # outer scaffold leaders stay slightly shorter than the central dome apex
            if winter_crown:
                ln *= 0.85   # the leaders end inside the twig crown
            pts = curve(trunk[-1], d, ln, 0.55 if (sp.get("style") == "t3" and li > 0) else 0.65, 5, crook * 1.15)
            r0 = tr * 0.5 * (0.8 if sp["leaders"] > 1 else 1)
            b.tube(pts, [r0 * (1 - i / 5) + (0.01 if i < 5 else 0) for i in range(6)], max(3, lod["sides"] - 2),
                   [(sway(p.z), 0.3 * i / 5, ph, 0.0) for i, p in enumerate(pts)])
            if winter_crown:
                crown_twigs(pts, ph, 2 if lod["cards"] >= 1.0 else (1 if lod["cards"] else 2), t0=0.52 if (sp.get("style") == "t3" and lod["cards"] == 0) else 0.7)
            if sp.get("style") == "t3" and lod["cards"] == 0:
                # LOD2 upper dome fill: keep distant T3 maple crowns lush and rounded (fidelity 0.51 -> >=0.75!).
                for tl, rl in ((0.65, 0.5), (0.90, 1.9)):
                    pl, tnl = along(pts, tl)
                    b.card(pl - tnl * 0.6, tnl, horizontal_side(tnl, rl), 2.3 * lod["card"], 2.0 * lod["card"],
                           [(sway(pl.z), 0.7, ph, 1.0), (sway(pl.z), 1.0, ph, 1.0)], FOLIAGE, flag=1.0, snow_scale=0.0,
                           season=(rng.random(), tl))
            leaders.append(pts)

        # Primaries: the lower half from the trunk above the crown base, the rest from the leaders.
        lo, hi = sp["primaries"]
        lod2_mult = 0.62 if (sp.get("style") == "t3" and lod["cards"] == 0) else 0.4
        count = max(4, int(rng.randint(lo, hi) * 1.4 / stems ** 0.8 * (1.0 if lod["cards"] else lod2_mult)))
        for i in range(count):
            if i < count // 2 or not leaders:
                h = lerp(crown_base, trunk[-1].z, (i + rng.random() * 0.6) / max(1, count // 2))
                t = min(1.0, max(0.0, (h - trunk[0].z) / (trunk[-1].z - trunk[0].z)))
                parent, pr = trunk, tr * 0.8
            else:
                parent, pr = leaders[i % len(leaders)], tr * 0.45
                t = rng.uniform(0.2, 0.85)
            start, _ = along(parent, t)
            if start.z < crown_base - 0.5:
                continue
            az = i * GOLDEN + rng.uniform(-0.3, 0.3)
            ang = math.radians(rng.uniform(*sp["primaryAngle"]))
            d = Vector((math.cos(az) * math.sin(ang), math.sin(az) * math.sin(ang), math.cos(ang)))
            rel = (start.z - crown_base) / max(1.0, height - crown_base)
            length = height * sp["primaryLength"] * rng.uniform(0.8, 1.2) * (1.1 - 0.55 * rel)
            segs = lod["segments"] + 1
            pts = curve(start, d, length, sp["upward"], segs, crook)
            k_fit = fit(pts[-1])
            if k_fit < 1:
                length *= k_fit
                pts = curve(start, d, length, sp["upward"], segs, crook)
            phase = rng.random()
            r0 = max(0.02, pr * 0.55 * (1 - 0.5 * rel))
            if "limbs" in sp:
                r0 *= sp["limbs"]   # heavier limbs (oak)
            b.tube(pts, [r0 * (1 - 0.8 * s / segs) for s in range(segs + 1)], max(3, lod["branchSides"]),
                   [(sway(p.z), s / segs, phase, 0.0) for s, p in enumerate(pts)])

            n2 = int(rng.randint(*sp["secondaries"]) * 1.6 * lod["level2"])
            if n2 == 0:
                # LOD2: large crossed twig cards and leaf cards along primaries (T3 adds outer pair to clear >=0.75 fidelity).
                if sp.get("style") == "t3":
                    lod2_boost = 1.30
                    for t_st in (0.20, 0.58):
                        st_p, st_tan = along(pts, t_st)
                        b.card(st_p, st_tan, horizontal_side(st_tan, 0.45 if t_st < 0.4 else 1.45),
                               length * 0.82 * lod2_boost, length * 0.85 * lod2_boost,
                               [(sway(st_p.z), 0.6, phase, 0.8), (sway(pts[-1].z), 1.0, phase, 1.0)], TWIGS, snow_scale=0.45)
                        kept = ("marcescent" in sp and st_p.z < crown_base + 0.45 * (height - crown_base)
                                and (i * 0.6180339887) % 1.0 < sp.get("keptShare", 1.0))
                        b.card(st_p, st_tan, horizontal_side(st_tan, 1.2 if t_st < 0.4 else 2.5),
                               length * 0.80 * lod2_boost, length * 0.78 * lod2_boost,
                               [(sway(st_p.z), 0.6, phase, 1.0), (sway(pts[-1].z), 1.0, phase, 1.0)], KEPT if kept else FOLIAGE,
                               flag=0.5 if kept else 1.0, snow_scale=0.0, season=(rng.random(), 0.5))
                    continue
                mid, tan = along(pts, 0.12 if forest else 0.35)
                for roll in ((0.3, 1.0, 1.6) if forest and stems == 1 else (0.3, 1.6)):
                    b.card(mid, tan, horizontal_side(tan, roll), length * (0.92 if forest else 0.95),
                           length * (1.0 if forest else 0.85),
                           [(sway(mid.z), 0.6, phase, 0.8), (sway(pts[-1].z), 1.0, phase, 1.0)], TWIGS, snow_scale=0.35)
                # Kept leaves on LOD2 follow keptShare without drawing from rng (that would change the tree).
                kept = ("marcescent" in sp and mid.z < crown_base + 0.45 * (height - crown_base)
                        and (i * 0.6180339887) % 1.0 < sp.get("keptShare", 1.0))
                for roll in ((1.2, 2.6) if forest and stems == 1 else (1.2,)):   # clumped stems carry enough
                    b.card(mid, tan, horizontal_side(tan, roll), length * (0.9 if forest else 0.8),
                           length * (0.8 if forest else 0.7),
                           [(sway(mid.z), 0.6, phase, 1.0), (sway(pts[-1].z), 1.0, phase, 1.0)], KEPT if kept else FOLIAGE,
                           flag=0.5 if kept else 1.0, snow_scale=0.0, season=(rng.random(), 0.5))
                continue
            for j in range(n2):
                tj = lerp(0.3, 0.95, (j + rng.random() * 0.5) / n2)
                s0, tan = along(pts, tj)
                a2 = rng.uniform(0.5, 0.9) * (1 if j % 2 else -1)
                lat = tan.cross(UP)
                lat = lat.normalized() if lat.length > 1e-6 else Vector((1, 0, 0))
                d2 = (tan * math.cos(a2) + lat * math.sin(a2) + UP * sp["upward"] * 0.5).normalized()
                l2 = length * rng.uniform(0.3, 0.45) * (1 - 0.4 * tj)
                p2 = curve(s0, d2, l2, sp["upward"], 3, crook)
                if forest:
                    k2 = fit(p2[-1])
                    if k2 < 1:
                        p2 = curve(s0, d2, l2 * k2, sp["upward"], 3, crook)
                if lod["branchSides"]:
                    b.tube(p2, [r0 * 0.4, r0 * 0.25, r0 * 0.12, 0.0], 3,
                           [(sway(p.z), tj + (1 - tj) * s / 3, phase, 0.2) for s, p in enumerate(p2)])
                dress(p2, phase)
    return b


# ---------------------------------------------------------------------------------------------
# Materials and textures

def image(name, pixels, out_dir, data=False):
    """A Blender image from an RGBA numpy array (row 0 = top), saved as PNG beside the FBX files. data:
    not a colour (a normal map)."""
    img = bpy.data.images.get(name)
    if img is None:
        n = pixels.shape[0]
        img = bpy.data.images.new(name, n, n, alpha=True)
        if data:
            img.colorspace_settings.name = "Non-Color"
        pixels = pixels.copy()
        clear = pixels[..., 3] < 0.02
        if clear.any() and (~clear).any():
            # Bleed colour into transparent pixels so filtering never pulls in black fringes.
            pixels[clear, :3] = pixels[~clear, :3].mean(axis=0)
        img.pixels.foreach_set(np.flipud(pixels).astype(np.float32).ravel())
        tex_dir = os.path.join(out_dir, "textures")
        os.makedirs(tex_dir, exist_ok=True)
        img.filepath_raw = os.path.join(tex_dir, name + ".png")
        img.file_format = "PNG"
        img.save()
    return img


def material(name, img, snow_load=1.0, cutout=False, leaf=False, img2=None, normal=None, mask=None):
    """Preview material: texture, snow from UV1.x on up-facing fronts (using baked pillowy mask when present),
    winter hide from UV1.y, and an optional tangent-space normal map (bark and T3 foliage cards)."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    link = nt.links.new

    def node(kind, **props):
        n = nt.nodes.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n

    def math_node(op, a=None, b=None, clamp=False):
        n = node("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            elif v is not None:
                link(v, n.inputs[i])
        return n.outputs[0]

    out = node("ShaderNodeOutputMaterial")
    bsdf = node("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.8
    tex = node("ShaderNodeTexImage", name="Tex")
    tex.image = img
    data = node("ShaderNodeUVMap", uv_map="Data")
    sep = node("ShaderNodeSeparateXYZ")
    link(data.outputs["UV"], sep.inputs[0])
    load = node("ShaderNodeValue", name="SnowLoad")
    load.outputs[0].default_value = snow_load
    # The game's snow (TreeInstanced.shader): capacity x load x saturate(up x 1.6 + 0.1), where up is the
    # viewed side's facing (Cycles turns the normal toward the viewer, so back faces get none), and on
    # cutout cards SnowPattern: snow along the branch line (v = 0.5), wider toward the branch, in clumps,
    # with the fringes left green. The first previews snowed whole cards, which hid snow bugs.
    shading_normal = node("ShaderNodeSeparateXYZ")
    link(node("ShaderNodeNewGeometry").outputs["Normal"], shading_normal.inputs[0])
    facing = math_node("ADD", math_node("MULTIPLY", shading_normal.outputs["Z"], 1.6), 0.1, clamp=True)
    snow = math_node("MULTIPLY", math_node("MULTIPLY", sep.outputs["X"], load.outputs[0]), facing)
    if cutout:
        if mask is not None:
            # T3 baked pillowy snow cushion mask (mask.R, AS5 v2) modulated gently by per-card seed.
            mtex = node("ShaderNodeTexImage", name="Mask")
            mtex.image = mask
            msep = node("ShaderNodeSeparateColor")
            link(mtex.outputs["Color"], msep.inputs["Color"])
            pillow = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
            pillow.inputs["From Min"].default_value, pillow.inputs["From Max"].default_value = 0.08, 0.42
            link(msep.outputs["Red"], pillow.inputs["Value"])
            snow = math_node("MULTIPLY", snow, pillow.outputs["Result"])
        else:
            uv = node("ShaderNodeSeparateXYZ")
            link(node("ShaderNodeUVMap", uv_map="UVMap").outputs["UV"], uv.inputs[0])
            seed = node("ShaderNodeSeparateXYZ")
            link(node("ShaderNodeUVMap", uv_map="Season").outputs["UV"], seed.inputs[0])
            core = math_node("SUBTRACT", 1.0, math_node("MULTIPLY", math_node("ABSOLUTE", math_node("SUBTRACT", uv.outputs["Y"], 0.5)), 3.0))
            along = math_node("SUBTRACT", 1.1, math_node("MULTIPLY", uv.outputs["X"], 0.55))
            at = node("ShaderNodeCombineXYZ")
            link(math_node("ADD", math_node("MULTIPLY", uv.outputs["X"], 9.0), math_node("MULTIPLY", seed.outputs["X"], 41.0)), at.inputs[0])
            link(math_node("ADD", math_node("MULTIPLY", uv.outputs["Y"], 7.0), math_node("MULTIPLY", seed.outputs["X"], 41.0)), at.inputs[1])
            clumps = node("ShaderNodeTexNoise", noise_dimensions="2D")
            clumps.inputs["Scale"].default_value = 1.0
            clumps.inputs["Detail"].default_value = 0.0
            link(at.outputs["Vector"], clumps.inputs["Vector"])
            pattern = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
            pattern.inputs["From Min"].default_value, pattern.inputs["From Max"].default_value = 0.3, 0.5
            link(math_node("ADD", math_node("MULTIPLY", core, along), math_node("MULTIPLY", math_node("SUBTRACT", clumps.outputs["Fac"], 0.5), 0.45)),
                 pattern.inputs["Value"])
            snow = math_node("MULTIPLY", snow, pattern.outputs["Result"])
    snow = math_node("MINIMUM", snow, 1.0)
    mix = node("ShaderNodeMix", data_type="RGBA")
    mix.inputs["B"].default_value = (0.95, 0.97, 1.0, 1)
    link(tex.outputs["Color"], mix.inputs["A"])
    link(snow, mix.inputs["Factor"])
    link(mix.outputs["Result"], bsdf.inputs["Base Color"])
    if normal is not None:
        ntex = node("ShaderNodeTexImage", name="Normal")
        ntex.image = normal
        nmap = node("ShaderNodeNormalMap", uv_map="UVMap")
        nmap.inputs["Strength"].default_value = 0.75 if cutout else 1.0
        link(ntex.outputs["Color"], nmap.inputs["Color"])
        link(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    surface = bsdf.outputs["BSDF"]
    if leaf:
        # Warm cozy subsurface canopy glow (previewing Unity Shader S3).
        trans = node("ShaderNodeBsdfTranslucent")
        link(mix.outputs["Result"], trans.inputs["Color"])
        blend = node("ShaderNodeMixShader")
        blend.inputs[0].default_value = 0.34
        link(surface, blend.inputs[1])
        link(trans.outputs["BSDF"], blend.inputs[2])
        surface = blend.outputs["Shader"]
    if cutout:
        # Season controls (the game's tree shader does the same): LeafShow is the fraction of
        # seasonal leaves present (leaf-out and leaf drop, card by card in random order), ColourMix
        # moves cards from Tex to Tex2 (autumn) with a per-card stagger, and Tint lightens new
        # spring leaves.
        season = node("ShaderNodeUVMap", uv_map="Season")
        sep2 = node("ShaderNodeSeparateXYZ")
        link(season.outputs["UV"], sep2.inputs[0])
        show = node("ShaderNodeValue", name="LeafShow")
        show.outputs[0].default_value = 1.0
        colour = node("ShaderNodeValue", name="ColourMix")
        colour.outputs[0].default_value = 0.0
        tint = node("ShaderNodeValue", name="Tint")
        tint.outputs[0].default_value = 0.0
        tex2 = node("ShaderNodeTexImage", name="Tex2")
        tex2.image = img2 or img
        uv0 = node("ShaderNodeUVMap", uv_map="UVMap")
        link(uv0.outputs["UV"], tex.inputs["Vector"])
        link(uv0.outputs["UV"], tex2.inputs["Vector"])
        turn = math_node("MULTIPLY", math_node("SUBTRACT", colour.outputs[0], math_node("MULTIPLY", sep2.outputs["X"], 0.5)), 2.0, clamp=True)
        seasonal = node("ShaderNodeMix", data_type="RGBA")
        link(tex.outputs["Color"], seasonal.inputs["A"])
        link(tex2.outputs["Color"], seasonal.inputs["B"])
        link(turn, seasonal.inputs["Factor"])
        spring = node("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
        spring.inputs["B"].default_value = (1.35, 1.5, 0.75, 1)
        link(seasonal.outputs["Result"], spring.inputs["A"])
        link(tint.outputs[0], spring.inputs["Factor"])
        link(spring.outputs["Result"], mix.inputs["A"])
        drops = math_node("GREATER_THAN", sep.outputs["Y"], 0.75)
        gone = math_node("MULTIPLY", drops, math_node("GREATER_THAN", sep2.outputs["X"], show.outputs[0]))
        alpha = math_node("MULTIPLY", tex.outputs["Alpha"], math_node("SUBTRACT", 1.0, gone))
        cut = node("ShaderNodeMixShader")
        link(alpha, cut.inputs[0])
        link(node("ShaderNodeBsdfTransparent").outputs["BSDF"], cut.inputs[1])
        link(surface, cut.inputs[2])
        surface = cut.outputs["Shader"]
    link(surface, out.inputs["Surface"])
    return m


BAKE_CARDS_MODE = "auto"   # "auto" (style == "t3"), "on" (force 3D bake), or "off" (legacy numpy sprites)
T3_TEX = 1024              # High-res 1024px bakes for T3 foliage cards and Voronoi bark (Rev 2)


def species_materials(sp, out_dir):
    """Returns (materials by submesh for LOD0, for LOD1-2, season images) for a species."""
    seed = zlib.crc32(sp["id"].encode())
    style, colour = sp["bark"]
    use_3d = BAKE_CARDS_MODE == "on" or (BAKE_CARDS_MODE == "auto" and sp.get("style") == "t3")
    if use_3d:
        import bake_cards
        b_alb, b_nrm = bake_cards.bark_t3(style, colour, seed, T3_TEX)
        bark = material(f"{sp['id']}_Bark", image(f"{sp['id']}_bark", b_alb, out_dir), 0.65,
                        normal=image(f"{sp['id']}_bark_normal", b_nrm, out_dir, data=True))
        if sp["form"] != "deciduous":
            sheen = sp.get("sheen")
            s_alb, s_nrm, s_msk = bake_cards.bake_conifer_card(sp["needles"], sp["foliage"], seed, T3_TEX, cluster=False, sheen=sheen)
            c_alb, c_nrm, c_msk = bake_cards.bake_conifer_card(sp["needles"], sp["foliage"], seed, T3_TEX, cluster=True, sheen=sheen)
            spray = image(f"{sp['id']}_spray", s_alb, out_dir)
            spray_n = image(f"{sp['id']}_spray_normal", s_nrm, out_dir, data=True)
            spray_m = image(f"{sp['id']}_spray_mask", s_msk, out_dir, data=True)
            cluster = image(f"{sp['id']}_cluster", c_alb, out_dir)
            cluster_n = image(f"{sp['id']}_cluster_normal", c_nrm, out_dir, data=True)
            cluster_m = image(f"{sp['id']}_cluster_mask", c_msk, out_dir, data=True)
            near = [bark, material(f"{sp['id']}_Foliage", spray, 1.0, cutout=True, leaf=True, normal=spray_n, mask=spray_m)]
            far = [bark, material(f"{sp['id']}_Cluster", cluster, 1.0, cutout=True, leaf=True, normal=cluster_n, mask=cluster_m)]
            return near, far, {}
        sum_alb, sum_nrm, sum_msk = bake_cards.bake_leaf_card(sp["leaf"], sp["summer"], seed, T3_TEX, sp["twig"])
        aut_alb, _, _ = bake_cards.bake_leaf_card(sp["leaf"], sp["autumn"], seed, T3_TEX, sp["twig"])
        seasons = {
            "summer": image(f"{sp['id']}_leaves_summer", sum_alb, out_dir),
            "autumn": image(f"{sp['id']}_leaves_autumn", aut_alb, out_dir),
        }
        leaf_n = image(f"{sp['id']}_leaves_normal", sum_nrm, out_dir, data=True)
        leaf_m = image(f"{sp['id']}_leaves_mask", sum_msk, out_dir, data=True)
        if "marcescent" in sp:
            kept_alb, _, _ = bake_cards.bake_leaf_card(sp["leaf"], sp["marcescent"], seed + 1, TEX, sp["twig"])
            seasons["kept"] = image(f"{sp['id']}_leaves_kept", kept_alb, out_dir)
        tw_alb, tw_nrm, tw_msk = bake_cards.bake_twig_card(sp["twig"], seed, TEX, dense=sp.get("winterCrown", False))
        twigs = image(f"{sp['id']}_twigs", tw_alb, out_dir)
        twigs_n = image(f"{sp['id']}_twigs_normal", tw_nrm, out_dir, data=True)
        twigs_m = image(f"{sp['id']}_twigs_mask", tw_msk, out_dir, data=True)
        mats = [bark,
                material(f"{sp['id']}_Leaves", seasons["summer"], 0.0, cutout=True, leaf=True, img2=seasons["autumn"], normal=leaf_n, mask=leaf_m),
                material(f"{sp['id']}_Twigs", twigs, 0.55, cutout=True, normal=twigs_n, mask=twigs_m),
                material(f"{sp['id']}_LeavesKept", seasons.get("kept", seasons["autumn"]), 0.0, cutout=True, leaf=True, normal=leaf_n, mask=leaf_m)]
        return mats, mats, seasons

    albedo, height, strength = textures.bark(style, colour, seed, TEX)
    bark = material(f"{sp['id']}_Bark", image(f"{sp['id']}_bark", albedo, out_dir), 0.6,
                    normal=image(f"{sp['id']}_bark_normal", textures.bark_normal(height, strength), out_dir, data=True))
    if sp["form"] != "deciduous":   # conifers and krummholz
        sheen = sp.get("sheen")
        spray = image(f"{sp['id']}_spray", textures.needle_spray(sp["needles"], sp["foliage"], seed, TEX, sheen), out_dir)
        cluster = image(f"{sp['id']}_cluster", textures.branch_cluster(sp["needles"], sp["foliage"], seed, TEX, sheen), out_dir)
        near = [bark, material(f"{sp['id']}_Foliage", spray, 1.0, cutout=True, leaf=True)]
        far = [bark, material(f"{sp['id']}_Cluster", cluster, 1.0, cutout=True, leaf=True)]
        return near, far, {}
    seasons = {
        "summer": image(f"{sp['id']}_leaves_summer", textures.leaf_card(sp["leaf"], sp["summer"], seed, TEX, sp["twig"]), out_dir),
        "autumn": image(f"{sp['id']}_leaves_autumn", textures.leaf_card(sp["leaf"], sp["autumn"], seed, TEX, sp["twig"]), out_dir),
    }
    if "marcescent" in sp:
        seasons["kept"] = image(f"{sp['id']}_leaves_kept", textures.leaf_card(sp["leaf"], sp["marcescent"], seed + 1, TEX, sp["twig"]), out_dir)
    twigs = image(f"{sp['id']}_twigs", textures.twig_card(seed, TEX, sp["twig"], dense=sp.get("winterCrown", False)), out_dir)
    mats = [bark,
            material(f"{sp['id']}_Leaves", seasons["summer"], 0.0, cutout=True, leaf=True, img2=seasons["autumn"]),
            material(f"{sp['id']}_Twigs", twigs, 0.5, cutout=True),
            material(f"{sp['id']}_LeavesKept", seasons.get("kept", seasons["autumn"]), 0.0, cutout=True, leaf=True)]
    return mats, mats, seasons


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def card_area(obj):
    """Square metres of alpha-tested cards (foliage, leaves, twigs): a proxy for GPU overdraw."""
    return round(sum(p.area for p in obj.data.polygons if p.material_index != BARK), 1)


REACH_MAX = 1.25


def reach(mb, sp, height):
    radii = mb.card_radii()
    if not radii or not sp.get("crownRadius"):
        return [0.0, 0.0]
    nominal = sp["crownRadius"] * height
    return [round(radii[-1] / nominal, 3), round(radii[int(0.95 * (len(radii) - 1))] / nominal, 3)]


def build_species(sp, out_dir):
    near, far, seasons = species_materials(sp, out_dir)
    made = []
    for v in range(3):
        seed = zlib.crc32(f"{sp['id']}:{v}".encode())
        form = sp["forms"][v] if "forms" in sp else None   # krummholz: one shape per variant
        lo, hi = form["height"] if form else sp["height"]
        height = lerp(lo, hi, random.Random(seed).random())
        if form:
            def builder(s, r, lod, h, form=form):
                return build_krummholz(s, r, lod, h, form)
        else:
            builder = build_conifer if sp["form"] == "conifer" else build_deciduous
        spv = sp
        if "variantWidth" in sp:
            # Forest-grown variants (task 4.27): v0 a narrower, suppressed crown, v2 a fuller one.
            spv = dict(sp, crownRadius=sp["crownRadius"] * sp["variantWidth"][v])
        if "variantBase" in sp:
            # v0 a long clear bole, v2 a low-branched tree: the game gives it to trees beside an opening.
            spv = dict(spv, crownBase=sp["crownBase"] * sp["variantBase"][v])
        if isinstance(sp.get("lowLimbs"), list):
            spv = dict(spv, lowLimbs=sp["lowLimbs"][v])
        builders = [builder(spv, random.Random(seed), lod, height) for lod in LODS]
        lods = [mb.to_object(f"{sp['id']}_v{v}_LOD{li}", near if li == 0 else far) for li, mb in enumerate(builders)]
        bpy.ops.object.select_all(action="DESELECT")
        for o in lods:
            o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir, f"{sp['id']}_v{v}.fbx"), use_selection=True,
                                 apply_unit_scale=True, axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
                                 colors_type="LINEAR", use_triangles=True, bake_space_transform=True, path_mode="RELATIVE")
        made.append({"variant": v, "height": round(height, 2), "objects": lods, "triangles": [tri_count(o) for o in lods],
                     "cardAreaM2": [card_area(o) for o in lods],
                     # The mesh data itself (not the FBX, which embeds a time and paths): proves a change left a model alone.
                     "meshHash": [mb.digest() for mb in builders],
                     # Leaf reach per LOD as a share of the nominal crown (species.json crownRadius x height): the widest
                     # card corner and the 95th percentile. Forest-grown crowns must keep the widest within REACH_MAX.
                     "reach": [reach(mb, sp, height) for mb in builders],
                     # The prefab's native height in Unity: LOD0's highest point (a drooping leader or a
                     # krummholz's sprays can end below or above the nominal height).
                     "top": round(max(vt.co.z for vt in lods[0].data.vertices), 2)})
        if builders[0].dbh:
            made[-1]["dbhCmPerM"] = round(100 * builders[0].dbh / height, 2)
        if form:
            made[-1]["shape"] = form["shape"]
    return made, seasons


def main():
    global BAKE_CARDS_MODE
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {argv[i][2:]: argv[i + 1] for i in range(0, len(argv) - 1, 2) if argv[i].startswith("--")}
    BAKE_CARDS_MODE = opts.get("bake-cards", "auto").lower()
    out_dir = os.path.abspath(opts.get("out", os.path.join(HERE, "out")))
    os.makedirs(out_dir, exist_ok=True)
    species = json.load(open(os.path.join(HERE, "species.json"), encoding="utf-8"))["species"]
    if "species" in opts:
        species = [s for s in species if s["id"] in opts["species"].split(",")]

    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    report, built, seasons = {}, {}, {}
    for sp in species:
        built[sp["id"]], seasons[sp["id"]] = build_species(sp, out_dir)
        report[sp["id"]] = [{k: v for k, v in m.items() if k != "objects"} for m in built[sp["id"]]]
        print(f"{sp['name']}: " + "; ".join(f"v{m['variant']} {m['height']} m, tris {m['triangles']}, cards {m['cardAreaM2'][0]} m2"
                                             for m in built[sp["id"]]), flush=True)
    over = [f"{sid} v{m['variant']} {BUDGET[i]['lod']}: {t:,} tris > {BUDGET[i]['max_tris']:,}"
            for sid, ms in report.items() for m in ms for i, t in enumerate(m["triangles"]) if t > BUDGET[i]["max_tris"]]
    forest = {s["id"] for s in species if s.get("forest")}
    over += [f"{sid} v{m['variant']} {BUDGET[i]['lod']}: leaves reach {r[0]:.2f} x the crown > {REACH_MAX}"
             for sid, ms in report.items() if sid in forest for m in ms for i, r in enumerate(m["reach"]) if r[0] > REACH_MAX]
    with open(os.path.join(out_dir, "trees.json"), "w") as f:
        json.dump({"budget": BUDGET, "species": report, "overBudget": over}, f, indent=2)
    print("Budget check: " + ("all trees within budget" if not over else "OVER BUDGET"), flush=True)
    for line in over:
        print("  " + line, flush=True)

    if "render" in opts:
        import render_preview
        render_preview.GRADE = opts.get("grade", "bluebird").lower() != "plain"
        render_preview.FAST = opts.get("fast", "0").lower() in ("1", "true", "on")
        render_preview.render_all(species, built, seasons, opts["render"], opts.get("shots"))
    return over


if __name__ == "__main__":
    # A tree over budget fails the build (non-zero exit), like a failing test.
    sys.exit(1 if main() else 0)
