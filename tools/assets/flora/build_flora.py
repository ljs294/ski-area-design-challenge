"""Builds regional ground flora (Western brush, Eastern brush, glade ferns, mowed/unmowed grass) in Blender 5.2.

    blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/build_flora.py -- \
        [--out DIR] [--render DIR] [--models id,id] [--pilot 1] [--grade bluebird|plain]

Uses 3D-modeled & Cycles-baked cards (albedo+alpha, tangent normal, snow/thickness mask) from
tools/assets/trees/bake_cards.py plus custom 3D fern/grass blade bakes, exports LOD0+LOD1 FBX per variant,
enforces budgets.json, and writes flora_report.json.
"""
import hashlib
import json
import math
import os
import random
import sys
import zlib

import bpy
import bmesh
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
TREES_DIR = os.path.abspath(os.path.join(HERE, "..", "trees"))
sys.path.insert(0, HERE)
sys.path.insert(0, TREES_DIR)

import bake_cards  # noqa: E402

UP = Vector((0.0, 0.0, 1.0))
GOLDEN = math.radians(137.508)
TEX = 512


def lerp(a, b, t):
    return a + (b - a) * t


def _hex_linear(h):
    return tuple((int(h[i:i + 2], 16) / 255.0) ** 2.2 for i in (1, 3, 5))


def save_image(name, pixels, out_dir, data=False):
    img = bpy.data.images.get(name)
    if img is None:
        h, w = pixels.shape[:2]
        img = bpy.data.images.new(name, w, h, alpha=True)
        if data:
            img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(np.flipud(pixels).astype(np.float32).ravel())
        tex_dir = os.path.join(out_dir, "textures")
        os.makedirs(tex_dir, exist_ok=True)
        img.filepath_raw = os.path.join(tex_dir, name + ".png")
        img.file_format = "PNG"
        img.save()
    return img


# ---------------------------------------------------------------------------------------------
# 3D-baked grass & fern cards (reusing bake_cards Cycles scene & normal/mask passes)

def _build_grass_card_mesh(style, colours, seed):
    """Build a 3D clump of tapered, gracefully arching grass blades (+ optional seed-heads / wildflowers)."""
    rng = random.Random(seed)
    pal = [_hex_linear(c) for c in colours]
    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    is_short = style == "short_grass"
    is_flower = style == "wildflower"
    n_blades = 26 if is_short else 22

    for i in range(n_blades):
        x0 = lerp(0.08, 0.92, (i + rng.uniform(0.1, 0.9)) / n_blades)
        h_blade = rng.uniform(0.50, 0.78) if is_short else rng.uniform(0.68, 0.94)
        lean_x = rng.uniform(-0.18, 0.18) * (0.6 if is_short else 1.1)
        w0 = rng.uniform(0.022, 0.036) if is_short else rng.uniform(0.018, 0.030)
        z_off = rng.uniform(0.0, 0.04)

        base_rgb = pal[0] if is_flower else rng.choice(pal)
        c_root = tuple(c * 0.62 for c in base_rgb) + (1.0,)
        c_tip = tuple(min(1.0, c * 1.28) for c in base_rgb) + (1.0,)

        segs = 5
        left_vs, right_vs = [], []
        for s in range(segs + 1):
            t = s / segs
            # Card UV: +Y is upward for grass/fern tufts, X is across the clump.
            px = x0 + lean_x * (t ** 1.7)
            py = 0.03 + h_blade * t
            pz = z_off + math.sin(t * math.pi) * 0.035 + t * 0.02
            hw = w0 * (1.0 - 0.88 * (t ** 1.35))
            if s < segs:
                left_vs.append(bm.verts.new(Vector((px - hw, py, pz))))
                right_vs.append(bm.verts.new(Vector((px + hw, py, pz))))
            else:
                tip = bm.verts.new(Vector((px, py, pz)))
                left_vs.append(tip)
                right_vs.append(tip)

        for s in range(segs):
            t0, t1 = s / segs, (s + 1) / segs
            c0 = tuple(lerp(a, b, t0) for a, b in zip(c_root, c_tip))
            c1 = tuple(lerp(a, b, t1) for a, b in zip(c_root, c_tip))
            vs = (left_vs[s], right_vs[s], left_vs[s + 1]) if s == segs - 1 else (left_vs[s], right_vs[s], right_vs[s + 1], left_vs[s + 1])
            try:
                f = bm.faces.new(vs)
            except ValueError:
                continue
            f.smooth = True
            for lp in f.loops:
                is_top = lp.vert in (left_vs[s + 1], right_vs[s + 1])
                lp[col_layer] = c1 if is_top else c0
                lp[data_layer] = (t1 if is_top else t0, 0.90, 1.0, 1.0)

        # Tall unmowed grass gets warm golden seed plumes on ~35% of blades; wildflower gets bright blossoms.
        if (style == "tall_grass" and rng.random() < 0.32) or (is_flower and len(pal) > 1 and rng.random() < 0.28):
            tx = x0 + lean_x
            ty = 0.03 + h_blade
            tz = z_off + 0.035
            blossom_col = (0.72, 0.62, 0.34, 1.0) if style == "tall_grass" else (rng.choice(pal[1:]) + (1.0,))
            rad = 0.022 if style == "tall_grass" else 0.036
            petals = 5 if is_flower else 4
            center = bm.verts.new(Vector((tx, ty, tz + 0.015)))
            ring = [bm.verts.new(Vector((tx + math.cos(2 * math.pi * k / petals) * rad,
                                         ty + math.sin(2 * math.pi * k / petals) * rad, tz))) for k in range(petals)]
            for k in range(petals):
                try:
                    f = bm.faces.new((center, ring[k], ring[(k + 1) % petals]))
                except ValueError:
                    continue
                f.smooth = True
                for lp in f.loops:
                    lp[col_layer] = blossom_col
                    lp[data_layer] = (0.95, 0.82, 1.0, 1.0)

    mesh = bpy.data.meshes.new("GrassCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _build_fern_card_mesh(colours, seed):
    """Build a sculpted 3D wood-fern frond running along +X (U) at Y = 0.5 (V)."""
    rng = random.Random(seed)
    pal = [_hex_linear(c) for c in colours]
    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    stem_col = tuple(c * 0.65 for c in pal[0]) + (1.0,)
    bake_cards._add_tube(bm, col_layer, data_layer,
                         [Vector((0.02, 0.50, 0.02)), Vector((0.48, 0.50, 0.05)), Vector((0.94, 0.50, 0.02))],
                         [0.012, 0.008, 0.003], 4, stem_col, trans=0.20)
    n_pairs = 11
    for i in range(n_pairs):
        u = 0.10 + 0.80 * i / (n_pairs - 1)
        env = math.sin(math.pi * min(1.0, u * 0.96 + 0.04)) ** 0.72
        pinna_len = 0.38 * env
        for sgn in (-1.0, 1.0):
            base = Vector((u, 0.50, 0.035))
            ang = sgn * (1.30 - 0.35 * u) + rng.uniform(-0.06, 0.06)
            c = rng.choice(pal)
            c_mid = tuple(x * 0.84 for x in c) + (1.0,)
            c_edge = tuple(min(1.0, x * 1.18) for x in c) + (1.0,)
            bake_cards._add_leaf(bm, col_layer, data_layer, base, ang, pinna_len, "birch", c_mid, c_edge, lift_z=0.03)

    mesh = bpy.data.meshes.new("FernCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def bake_flora_textures(spec, out_dir):
    """Bake 3D albedo+alpha (summer & autumn), tangent normal, and snow/thickness mask for one ground flora model."""
    sid = spec["id"]
    seed = zlib.crc32(sid.encode())
    style = spec["cardStyle"]

    if style == "juniper":
        s_alb, s_nrm, s_msk = bake_cards.bake_conifer_card("fir", spec["summer"], seed, TEX, cluster=False)
        a_alb = s_alb
    elif style in ("willow", "broadleaf"):
        leaf_shape = "birch" if style == "willow" else "maple"
        s_alb, s_nrm, s_msk = bake_cards.bake_leaf_card(leaf_shape, spec["summer"], seed, TEX, spec["wood"])
        a_alb, _, _ = bake_cards.bake_leaf_card(leaf_shape, spec["autumn"], seed, TEX, spec["wood"])
    elif style == "fern":
        m_s = _build_fern_card_mesh(spec["summer"], seed)
        s_alb, s_nrm, s_msk = bake_cards._bake_card_maps(m_s, TEX, samples=16, is_conifer=False)
        m_a = _build_fern_card_mesh(spec["autumn"], seed)
        a_alb, _, _ = bake_cards._bake_card_maps(m_a, TEX, samples=16, is_conifer=False)
    else:
        m_s = _build_grass_card_mesh(style, spec["summer"], seed)
        s_alb, s_nrm, s_msk = bake_cards._bake_card_maps(m_s, TEX, samples=16, is_conifer=False)
        m_a = _build_grass_card_mesh(style, spec["autumn"], seed)
        a_alb, _, _ = bake_cards._bake_card_maps(m_a, TEX, samples=16, is_conifer=False)

    return {
        "summer": save_image(f"{sid}_summer", s_alb, out_dir),
        "autumn": save_image(f"{sid}_autumn", a_alb, out_dir),
        "normal": save_image(f"{sid}_normal", s_nrm, out_dir, data=True),
        "mask": save_image(f"{sid}_mask", s_msk, out_dir, data=True),
    }


def make_preview_mat(name, imgs, evergreen=False, snow_cap=0.5):
    """Blender preview material matching GroundFlora.shader (seasons, normal map, baked pillowy snow cap)."""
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

    out = node("ShaderNodeOutputMaterial")
    bsdf = node("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.78

    uv0 = node("ShaderNodeUVMap", uv_map="UVMap")
    tex_s = node("ShaderNodeTexImage", name="TexSummer")
    tex_s.image = imgs["summer"]
    tex_a = node("ShaderNodeTexImage", name="TexAutumn")
    tex_a.image = imgs["autumn"]
    tex_n = node("ShaderNodeTexImage", name="TexNormal")
    tex_n.image = imgs["normal"]
    tex_m = node("ShaderNodeTexImage", name="TexMask")
    tex_m.image = imgs["mask"]
    for t in (tex_s, tex_a, tex_n, tex_m):
        link(uv0.outputs["UV"], t.inputs["Vector"])

    autumn_mix = node("ShaderNodeValue", name="AutumnMix")
    autumn_mix.outputs[0].default_value = 0.0
    snow_load = node("ShaderNodeValue", name="SnowLoad")
    snow_load.outputs[0].default_value = 0.0
    leaf_show = node("ShaderNodeValue", name="LeafShow")
    leaf_show.outputs[0].default_value = 1.0

    col_season = node("ShaderNodeMix", data_type="RGBA")
    link(autumn_mix.outputs[0], col_season.inputs["Factor"])
    link(tex_s.outputs["Color"], col_season.inputs["A"])
    link(tex_a.outputs["Color"], col_season.inputs["B"])

    # Snow cap on upper-facing surfaces scaled by baked mask.R and snow_cap.
    geo = node("ShaderNodeNewGeometry")
    sep_n = node("ShaderNodeSeparateXYZ")
    link(geo.outputs["Normal"], sep_n.inputs[0])
    sep_m = node("ShaderNodeSeparateColor")
    link(tex_m.outputs["Color"], sep_m.inputs["Color"])

    up = node("ShaderNodeMath", operation="ADD", use_clamp=True)
    up_mul = node("ShaderNodeMath", operation="MULTIPLY")
    up_mul.inputs[1].default_value = 1.5
    link(sep_n.outputs["Z"], up_mul.inputs[0])
    link(up_mul.outputs[0], up.inputs[0])
    up.inputs[1].default_value = 0.15

    sn1 = node("ShaderNodeMath", operation="MULTIPLY")
    link(snow_load.outputs[0], sn1.inputs[0])
    sn1.inputs[1].default_value = snow_cap
    sn2 = node("ShaderNodeMath", operation="MULTIPLY", use_clamp=True)
    link(sn1.outputs[0], sn2.inputs[0])
    link(up.outputs[0], sn2.inputs[1])
    sn3 = node("ShaderNodeMath", operation="MULTIPLY", use_clamp=True)
    link(sn2.outputs[0], sn3.inputs[0])
    pillow = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
    pillow.inputs["From Min"].default_value, pillow.inputs["From Max"].default_value = 0.10, 0.55
    link(sep_m.outputs["Red"], pillow.inputs["Value"])
    link(pillow.outputs["Result"], sn3.inputs[1])

    col_final = node("ShaderNodeMix", data_type="RGBA")
    col_final.inputs["B"].default_value = (0.91, 0.94, 0.97, 1.0)
    link(sn3.outputs[0], col_final.inputs["Factor"])
    link(col_season.outputs["Result"], col_final.inputs["A"])
    link(col_final.outputs["Result"], bsdf.inputs["Base Color"])

    nmap = node("ShaderNodeNormalMap", uv_map="UVMap")
    nmap.inputs["Strength"].default_value = 0.7
    link(tex_n.outputs["Color"], nmap.inputs["Color"])
    link(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    trans = node("ShaderNodeBsdfTranslucent")
    link(col_final.outputs["Result"], trans.inputs["Color"])
    lit = node("ShaderNodeMixShader")
    lit.inputs[0].default_value = 0.22
    link(bsdf.outputs["BSDF"], lit.inputs[1])
    link(trans.outputs["BSDF"], lit.inputs[2])

    alpha = tex_s.outputs["Alpha"]
    if not evergreen:
        a_mul = node("ShaderNodeMath", operation="MULTIPLY", use_clamp=True)
        link(alpha, a_mul.inputs[0])
        link(leaf_show.outputs[0], a_mul.inputs[1])
        alpha = a_mul.outputs[0]

    cut = node("ShaderNodeMixShader")
    link(alpha, cut.inputs[0])
    link(node("ShaderNodeBsdfTransparent").outputs["BSDF"], cut.inputs[1])
    link(lit.outputs["Shader"], cut.inputs[2])
    link(cut.outputs["Shader"], out.inputs["Surface"])
    return m


def make_wood_mat(name, wood_hex):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = _hex_linear(wood_hex) + (1.0,)
    bsdf.inputs["Roughness"].default_value = 0.86
    return m


# ---------------------------------------------------------------------------------------------
# Low-poly procedural mesh builders (LOD0 and LOD1)

class FloraBuilder:
    def __init__(self):
        self.verts, self.wind, self.faces, self.mats = [], [], [], []
        self.uv0, self.uv1, self.uv2 = [], [], []

    def add_quad(self, pts, wind, uvs, mat_idx, snow_cap, seasonal, seed_r, height_f):
        base = len(self.verts)
        for p, w in zip(pts, wind):
            self.verts.append(tuple(p))
            self.wind.append(w)
        self.faces.append((base, base + 1, base + 2, base + 3))
        self.mats.append(mat_idx)
        for uv in uvs:
            self.uv0.append(uv)
            self.uv1.append((snow_cap, seasonal))
            self.uv2.append((seed_r, height_f))

    def add_stem(self, pts, radii, sides, mat_idx, snow_cap, height_max):
        rings = []
        for i, (p, r) in enumerate(zip(pts, radii)):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            up = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            u = t.cross(up).normalized()
            v = t.cross(u).normalized()
            ring = []
            sway = min(1.0, max(0.0, p.z / max(height_max, 0.1))) ** 2 * 0.45
            for k in range(sides):
                a = 2 * math.pi * k / sides
                self.verts.append(tuple(p + (u * math.cos(a) + v * math.sin(a)) * r))
                self.wind.append((sway, 0.25 * (i / max(1, len(pts) - 1)), 0.0, 0.0))
                ring.append(len(self.verts) - 1)
            rings.append(ring)
        for i, (r0, r1) in enumerate(zip(rings[:-1], rings[1:])):
            for k in range(sides):
                kn = (k + 1) % sides
                self.faces.append((r0[k], r0[kn], r1[kn], r1[k]))
                self.mats.append(mat_idx)
                for u, v in ((k / sides, i), ((k + 1) / sides, i), ((k + 1) / sides, i + 1), (k / sides, i + 1)):
                    self.uv0.append((u, v))
                    self.uv1.append((snow_cap * 0.7, 0.0))
                    self.uv2.append((0.5, min(1.0, (i + 1) / max(1, len(rings) - 1))))

    def digest(self):
        h = hashlib.sha256()
        for p in (self.verts, self.faces, self.mats, self.uv0, self.uv1):
            h.update(repr(p).encode())
        return h.hexdigest()[:16]

    def to_object(self, name, materials):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        for m in materials:
            mesh.materials.append(m)
        mesh.polygons.foreach_set("material_index", self.mats)
        mesh.polygons.foreach_set("use_smooth", [True] * len(self.faces))
        for uv_name, data in (("UVMap", self.uv0), ("Data", self.uv1), ("Season", self.uv2)):
            layer = mesh.uv_layers.new(name=uv_name)
            layer.data.foreach_set("uv", [c for pair in data for c in pair])
        col = mesh.color_attributes.new(name="Wind", type="FLOAT_COLOR", domain="POINT")
        col.data.foreach_set("color", [c for rgba in self.wind for c in rgba])
        mesh.update()
        o = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(o)
        return o


def build_shrub(spec, rng, height, radius, lod_idx):
    """Build a multi-stemmed woody shrub with domed T3 foliage card clusters (<= 350 tris LOD0, <= 90 LOD1)."""
    b = FloraBuilder()
    seasonal = 0.0 if spec["evergreen"] else 1.0
    snow_cap = spec["snowCap"]
    # Woody framework (stays visible in winter on deciduous bushes like hobblebush/alder).
    n_stems = 7 if lod_idx == 0 else 4
    sides = 4 if lod_idx == 0 else 3
    stem_tips = []
    for i in range(n_stems):
        az = i * GOLDEN + rng.uniform(-0.25, 0.25)
        spread = radius * rng.uniform(0.45, 0.85)
        h_s = height * rng.uniform(0.65, 1.0)
        d = Vector((math.cos(az), math.sin(az), 0.0))
        p0 = Vector((d.x * 0.05, d.y * 0.05, -0.06))
        p1 = d * (spread * 0.50) + Vector((0, 0, h_s * 0.58))
        p2 = d * spread + Vector((0, 0, h_s * 0.92))
        b.add_stem([p0, p1, p2], [0.026, 0.015, 0.006], sides, 0, snow_cap, height)
        stem_tips.append((p1, d, h_s * 0.58))
        stem_tips.append((p2, d, h_s * 0.92))

    # Overlapping foliage bough cards forming a lush, pillowy tycoon bush dome.
    n_cards = 36 if lod_idx == 0 else 12
    for c in range(n_cards):
        base_p, out_d, z_est = stem_tips[c % len(stem_tips)]
        az = c * GOLDEN + rng.uniform(-0.35, 0.35)
        tilt = rng.uniform(0.18, 0.72) if spec["evergreen"] else rng.uniform(0.12, 0.65)
        d = (Vector((math.cos(az), math.sin(az), 0.0)) * math.cos(tilt) + UP * math.sin(tilt)).normalized()
        side = d.cross(UP)
        side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
        # Roll card slightly so upper surfaces catch snow cleanly.
        roll = rng.uniform(-0.35, 0.35)
        nrm = side.cross(d).normalized()
        side = (side * math.cos(roll) + nrm * math.sin(roll)).normalized()

        ln = radius * rng.uniform(0.55, 0.85) * (1.25 if lod_idx == 1 else 1.0)
        wd = ln * rng.uniform(0.70, 0.95)
        anchor = base_p * rng.uniform(0.45, 0.92) + Vector((0, 0, rng.uniform(-0.05, 0.08)))
        anchor.z = max(0.06, anchor.z)
        p00 = anchor - side * (wd * 0.5)
        p01 = anchor + side * (wd * 0.5)
        p11 = anchor + d * ln + side * (wd * 0.5)
        p10 = anchor + d * ln - side * (wd * 0.5)
        hf = min(1.0, max(0.0, anchor.z / max(height, 0.1)))
        ph = rng.random()
        sw0 = hf * hf * 0.45
        sw1 = min(1.0, (hf + 0.35) ** 2 * 0.55)
        b.add_quad(
            (p00, p10, p11, p01),
            ((sw0, 0.3, ph, 0.4), (sw1, 0.9, ph, 1.0), (sw1, 0.9, ph, 1.0), (sw0, 0.3, ph, 0.4)),
            ((0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)),
            1, snow_cap, seasonal, rng.random(), hf,
        )
    return b


def build_fern(spec, rng, height, radius, lod_idx):
    """Build a radial rosette of gracefully arching fern fronds (<= 48 tris LOD0, <= 16 LOD1)."""
    b = FloraBuilder()
    n_fronds = 7 if lod_idx == 0 else 4
    segs = 3 if lod_idx == 0 else 2
    for i in range(n_fronds):
        az = i * (2 * math.pi / n_fronds) + rng.uniform(-0.18, 0.18)
        d = Vector((math.cos(az), math.sin(az), 0.0))
        side = Vector((-d.y, d.x, 0.0))
        ln = radius * rng.uniform(0.85, 1.15)
        wd = ln * 0.52
        h_peak = height * rng.uniform(0.82, 1.12)
        ph = rng.random()
        seed_r = rng.random()
        prev_l = prev_r = None
        for s in range(segs + 1):
            u = s / segs
            z = math.sin(u * math.pi * 0.82) * h_peak + 0.02
            p = d * (u * ln) + Vector((0, 0, z))
            cur_l = p - side * (wd * 0.5)
            cur_r = p + side * (wd * 0.5)
            if s > 0:
                u0 = (s - 1) / segs
                sw0, sw1 = u0 * u0 * 0.5, u * u * 0.8
                b.add_quad(
                    (prev_l, cur_l, cur_r, prev_r),
                    ((sw0, u0, ph, u0), (sw1, u, ph, u), (sw1, u, ph, u), (sw0, u0, ph, u0)),
                    ((u0, 0.0), (u, 0.0), (u, 1.0), (u0, 1.0)),
                    0, spec["snowCap"], 1.0, seed_r, min(1.0, z / max(height, 0.1)),
                )
            prev_l, prev_r = cur_l, cur_r
    return b


def build_grass_tuft(spec, rng, height, radius, lod_idx):
    """Build an overlapping star/bent-card tuft of grass blades (<= 48 tris LOD0, <= 16 LOD1)."""
    b = FloraBuilder()
    n_cards = 5 if lod_idx == 0 else 2
    for i in range(n_cards):
        az = i * (math.pi / n_cards) + rng.uniform(-0.22, 0.22)
        off_r = radius * rng.uniform(0.0, 0.22)
        center = Vector((math.cos(az + 1.5) * off_r, math.sin(az + 1.5) * off_r, -0.02))
        side = Vector((math.cos(az), math.sin(az), 0.0))
        lean = Vector((-side.y, side.x, 0.0)) * rng.uniform(-0.12, 0.12) * height
        w = radius * rng.uniform(0.85, 1.15)
        h = height * rng.uniform(0.85, 1.12)
        ph = rng.random()
        seed_r = rng.random()
        segs = 2 if lod_idx == 0 else 1
        for s in range(segs):
            t0, t1 = s / segs, (s + 1) / segs
            c0 = center + lean * (t0 * t0) + UP * (h * t0)
            c1 = center + lean * (t1 * t1) + UP * (h * t1)
            p00, p01 = c0 - side * w, c0 + side * w
            p10, p11 = c1 - side * w, c1 + side * w
            b.add_quad(
                (p00, p01, p11, p10),
                ((t0 * t0, t0, ph, t0), (t0 * t0, t0, ph, t0), (t1 * t1, t1, ph, t1), (t1 * t1, t1, ph, t1)),
                ((0.0, t0), (1.0, t0), (1.0, t1), (0.0, t1)),
                0, spec["snowCap"], 1.0, seed_r, t1,
            )
    return b


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def build_model(spec, out_dir):
    imgs = bake_flora_textures(spec, out_dir)
    fol_mat = make_preview_mat(f"{spec['id']}_Foliage", imgs, spec["evergreen"], spec["snowCap"])
    mats = [make_wood_mat(f"{spec['id']}_Wood", spec["wood"]), fol_mat] if spec["category"] == "shrub" else [fol_mat]
    fn = build_shrub if spec["category"] == "shrub" else (build_fern if spec["category"] == "fern" else build_grass_tuft)

    made = []
    for v in range(spec["variants"]):
        seed = zlib.crc32(f"{spec['id']}:{v}".encode())
        rng_h = random.Random(seed)
        h = lerp(spec["height"][0], spec["height"][1], rng_h.random())
        r = lerp(spec["radius"][0], spec["radius"][1], rng_h.random())
        builders = [fn(spec, random.Random(seed + li * 13), h, r, li) for li in range(2)]
        lods = [mb.to_object(f"{spec['id']}_v{v}_LOD{li}", mats) for li, mb in enumerate(builders)]
        bpy.ops.object.select_all(action="DESELECT")
        for o in lods:
            o.select_set(True)
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(out_dir, f"{spec['id']}_v{v}.fbx"),
            use_selection=True, apply_unit_scale=True, axis_forward="-Z", axis_up="Y",
            mesh_smooth_type="FACE", colors_type="LINEAR", use_triangles=True,
            bake_space_transform=True, path_mode="RELATIVE",
        )
        made.append({
            "variant": v,
            "height": round(h, 3),
            "radius": round(r, 3),
            "objects": lods,
            "triangles": [tri_count(o) for o in lods],
            "meshHash": [mb.digest() for mb in builders],
        })
    return made


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {argv[i][2:]: argv[i + 1] for i in range(0, len(argv) - 1, 2) if argv[i].startswith("--")}
    out_dir = os.path.abspath(opts.get("out", os.path.join(HERE, "out")))
    os.makedirs(out_dir, exist_ok=True)

    models = json.load(open(os.path.join(HERE, "flora.json"), encoding="utf-8"))["models"]
    budgets = json.load(open(os.path.join(HERE, "budgets.json"), encoding="utf-8"))["categories"]
    if opts.get("pilot", "0") in ("1", "true", "on"):
        models = [m for m in models if m.get("pilot")]
    if "models" in opts:
        wanted = set(opts["models"].split(","))
        models = [m for m in models if m["id"] in wanted]

    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)

    report, built = {}, {}
    over = []
    for spec in models:
        built[spec["id"]] = build_model(spec, out_dir)
        report[spec["id"]] = [{k: v for k, v in m.items() if k != "objects"} for m in built[spec["id"]]]
        max_t = budgets[spec["category"]]["maxTris"]
        for m in built[spec["id"]]:
            for li, t in enumerate(m["triangles"]):
                if t > max_t[li]:
                    over.append(f"{spec['id']} v{m['variant']} LOD{li}: {t} tris > {max_t[li]}")
        print(f"{spec['name']}: " + "; ".join(f"v{m['variant']} h={m['height']}m tris={m['triangles']}" for m in built[spec["id"]]), flush=True)

    with open(os.path.join(out_dir, "flora_report.json"), "w", encoding="utf-8") as f:
        json.dump({"budgets": budgets, "models": report, "overBudget": over}, f, indent=2)
    print("Flora budget check: " + ("PASS" if not over else "OVER BUDGET"), flush=True)
    for line in over:
        print("  " + line, flush=True)

    if "render" in opts:
        import render_flora
        import render_preview
        render_flora.GRADE = opts.get("grade", "bluebird").lower() != "plain"
        render_preview.FAST = opts.get("fast", "0").lower() in ("1", "true", "on")
        render_flora.render_all(models, built, opts["render"])
    return over


if __name__ == "__main__":
    sys.exit(1 if main() else 0)
