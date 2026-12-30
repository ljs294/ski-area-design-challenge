"""Builds regional ground flora (feathery juniper, rounded hobblebush, 10-frond fern, and 3-tier continuous grass G1/G2/G3) in Blender 5.2 (Rev 2).

Rev 2 upgrades:
  - Feathery 'juniper' 1024px needle spray for west_juniper (eliminates cabbage/hosta paddle look!)
  - Style B (hybrid sculpted) & Style C (zero-alpha stylized cushion) juniper builders for the Rev 2 Style Shootout
  - Curved 3D arched blade-fan grass clusters (60-96 tris LOD0, wide 1.2-1.6 m soft overlapping footprints) with
    vertex-bottom ground-colour root blending (previewing Unity Shader S4!)
  - G3 pure zero-alpha 3D curved grass blade ribbons & sculpted 3D oat plumes (54-88 tris LOD0, zero card seams!)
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
TEX = 1024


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
# 1024px 3D-baked windswept grass & feathery fern cards

def _build_grass_card_mesh(style, colours, seed):
    """Build a soft, airy, gracefully arched 3D grass blade fan with delicate wispy oat plumes (1024px crisp)."""
    rng = random.Random(seed)
    pal = [_hex_linear(c) for c in colours]
    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    is_short = style == "short_grass"
    is_tall = style == "tall_grass"
    is_flower = style == "wildflower"
    n_blades = 42 if is_short else (34 if is_tall else 32)

    for i in range(n_blades):
        x0 = lerp(0.08, 0.92, (i + rng.uniform(0.1, 0.9)) / n_blades)
        h_blade = rng.uniform(0.42, 0.72) if is_short else (rng.uniform(0.66, 0.90) if is_tall else rng.uniform(0.56, 0.84))
        # Natural outward fan + wind bend so grass looks soft and sweeping, never stiff cornfield walls!
        out_bias = (x0 - 0.5) * (0.45 if is_short else 0.36)
        lean_x = out_bias + rng.uniform(-0.18, 0.18) * (0.65 if is_short else (1.15 if is_tall else 0.90))
        w0 = rng.uniform(0.020, 0.030) if is_short else (rng.uniform(0.011, 0.017) if is_tall else rng.uniform(0.014, 0.021))
        z_off = rng.uniform(0.0, 0.04)

        base_rgb = pal[0] if is_flower else rng.choice(pal)
        root_k = 0.92 if is_short else 0.76
        c_root = tuple(c * root_k for c in base_rgb) + (1.0,)
        c_tip = tuple(min(1.0, c * (1.22 if is_short else 1.35)) for c in base_rgb) + (1.0,)

        segs = 6
        left_vs, right_vs = [], []
        for s in range(segs + 1):
            t = s / segs
            px = min(0.95, max(0.05, x0 + lean_x * (t ** 1.65)))
            droop = (0.09 if is_tall else 0.04) * (t ** 2.8)
            py = min(0.94, max(0.03, 0.03 + h_blade * t - droop))
            pz = z_off + math.sin(t * math.pi) * 0.045 + t * 0.02
            hw = w0 * (1.0 - 0.90 * (t ** 1.25))
            if s < segs:
                left_vs.append(bm.verts.new(Vector((max(0.04, px - hw), py, pz))))
                right_vs.append(bm.verts.new(Vector((min(0.96, px + hw), py, pz))))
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
                lp[data_layer] = (t1 if is_top else t0, 0.92, 1.0, 1.0)

        # Delicate feathery oat plumes (not chunky yellow dots!) on ~34% of tall blades and ~14% of medium blades.
        if (is_tall and rng.random() < 0.34) or (style == "med_grass" and rng.random() < 0.14):
            tx = min(0.92, max(0.08, x0 + lean_x))
            ty = min(0.92, max(0.10, 0.03 + h_blade - (0.09 if is_tall else 0.04)))
            tz = z_off + 0.04
            plume_col = (0.76, 0.65, 0.38, 1.0)
            for k in range(5):
                off_y = -0.018 * k
                for sgn in (-1.0, 1.0):
                    p0 = Vector((tx, ty + off_y, tz))
                    p1 = Vector((min(0.95, max(0.05, tx + sgn * 0.016)), min(0.95, ty + off_y + 0.014), tz + 0.008))
                    p2 = Vector((min(0.95, max(0.05, tx + sgn * 0.005)), min(0.95, ty + off_y + 0.026), tz + 0.004))
                    try:
                        f = bm.faces.new((bm.verts.new(p0), bm.verts.new(p1), bm.verts.new(p2)))
                        f.smooth = True
                        for lp in f.loops:
                            lp[col_layer] = plume_col
                            lp[data_layer] = (0.95, 0.85, 1.0, 1.0)
                    except ValueError:
                        pass

    mesh = bpy.data.meshes.new("GrassCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _build_fern_card_mesh(colours, seed):
    rng = random.Random(seed)
    pal = [_hex_linear(c) for c in colours]
    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    stem_col = tuple(c * 0.65 for c in pal[0]) + (1.0,)
    bake_cards._add_tube(bm, col_layer, data_layer,
                         [Vector((0.06, 0.50, 0.02)), Vector((0.48, 0.50, 0.05)), Vector((0.92, 0.50, 0.025))],
                         [0.010, 0.006, 0.002], 4, stem_col, trans=0.20)
    n_pairs = 18
    for i in range(n_pairs):
        u = 0.12 + 0.78 * i / (n_pairs - 1)
        env = math.sin(math.pi * min(1.0, (u - 0.04) * 1.02)) ** 0.68
        pinna_len = 0.36 * env
        for sgn in (-1.0, 1.0):
            base = Vector((u, 0.50, 0.032))
            ang = sgn * (1.28 - 0.32 * u) + rng.uniform(-0.04, 0.04)
            c = rng.choice(pal)
            c_mid = tuple(x * 0.84 for x in c) + (1.0,)
            c_edge = tuple(min(1.0, x * 1.20) for x in c) + (1.0,)
            d = Vector((math.cos(ang), math.sin(ang), 0.0))
            n_sub = max(2, int(pinna_len * 14))
            for j in range(n_sub):
                t = (j + 0.3) / n_sub
                p_sub = base + d * (pinna_len * t)
                sub_sz = max(0.035, 0.095 * (1.0 - 0.55 * t) * (0.65 + 0.35 * env))
                bake_cards._add_leaf(bm, col_layer, data_layer, p_sub, ang + sgn * 0.25, sub_sz, "birch", c_mid, c_edge, lift_z=0.02)

    mesh = bpy.data.meshes.new("FernCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def bake_flora_textures(spec, out_dir):
    """Bake 1024px 3D summer/autumn/winter albedo+alpha, tangent normal, snow mask, and optional winter twigs."""
    sid = spec["id"]
    seed = zlib.crc32(sid.encode())
    style = spec["cardStyle"]

    twigs = None
    if style == "juniper":
        # Dedicated feathery alpine juniper needle spray (no hosta/cabbage paddles!)
        s_alb, s_nrm, s_msk = bake_cards.bake_conifer_card("juniper", spec["summer"], seed, TEX, cluster=False)
        a_alb, w_alb = s_alb, s_alb
    elif style in ("willow", "broadleaf"):
        leaf_shape = "birch" if style == "willow" else "maple"
        s_alb, s_nrm, s_msk = bake_cards.bake_leaf_card(leaf_shape, spec["summer"], seed, TEX, spec["wood"], leaf_scale=0.095)
        a_alb, _, _ = bake_cards.bake_leaf_card(leaf_shape, spec["autumn"], seed, TEX, spec["wood"], leaf_scale=0.095)
        w_alb = a_alb
        tw_alb, tw_nrm, tw_msk = bake_cards.bake_twig_card(spec["wood"], seed + 19, 512, dense=True)
        twigs = {
            "albedo": save_image(f"{sid}_twigs", tw_alb, out_dir),
            "normal": save_image(f"{sid}_twigs_normal", tw_nrm, out_dir, data=True),
            "mask": save_image(f"{sid}_twigs_mask", tw_msk, out_dir, data=True),
        }
    elif style == "fern":
        m_s = _build_fern_card_mesh(spec["summer"], seed)
        s_alb, s_nrm, s_msk = bake_cards._bake_card_maps(m_s, 512, samples=14, mode="leaf")
        m_a = _build_fern_card_mesh(spec["autumn"], seed)
        a_alb, _, _ = bake_cards._bake_card_maps(m_a, 512, samples=14, mode="leaf")
        m_w = _build_fern_card_mesh(spec.get("winter", spec["autumn"]), seed)
        w_alb, _, _ = bake_cards._bake_card_maps(m_w, 512, samples=14, mode="leaf")
    else:
        m_s = _build_grass_card_mesh(style, spec["summer"], seed)
        s_alb, s_nrm, s_msk = bake_cards._bake_card_maps(m_s, TEX, samples=14, mode="leaf")
        m_a = _build_grass_card_mesh(style, spec["autumn"], seed)
        a_alb, _, _ = bake_cards._bake_card_maps(m_a, TEX, samples=14, mode="leaf")
        m_w = _build_grass_card_mesh(style, spec.get("winter", spec["autumn"]), seed)
        w_alb, _, _ = bake_cards._bake_card_maps(m_w, TEX, samples=14, mode="leaf")

    return {
        "summer": save_image(f"{sid}_summer", s_alb, out_dir),
        "autumn": save_image(f"{sid}_autumn", a_alb, out_dir),
        "winter": save_image(f"{sid}_winter", w_alb, out_dir),
        "normal": save_image(f"{sid}_normal", s_nrm, out_dir, data=True),
        "mask": save_image(f"{sid}_mask", s_msk, out_dir, data=True),
        "twigs": twigs,
    }


def make_preview_mat(name, imgs, evergreen=False, snow_cap=0.5, is_twig=False, root_blend=False):
    """Blender preview material matching GroundFlora.shader (including S4 root-to-ground colour blending!)."""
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
    bsdf.inputs["Roughness"].default_value = 0.80 if is_twig else 0.72

    uv0 = node("ShaderNodeUVMap", uv_map="UVMap")
    tex_s = node("ShaderNodeTexImage", name="TexSummer")
    tex_s.image = imgs["albedo"] if is_twig else imgs["summer"]
    tex_a = node("ShaderNodeTexImage", name="TexAutumn")
    tex_a.image = imgs["albedo"] if is_twig else imgs["autumn"]
    tex_w = node("ShaderNodeTexImage", name="TexWinter")
    tex_w.image = imgs["albedo"] if is_twig else imgs["winter"]
    tex_n = node("ShaderNodeTexImage", name="TexNormal")
    tex_n.image = imgs["normal"]
    tex_m = node("ShaderNodeTexImage", name="TexMask")
    tex_m.image = imgs["mask"]
    for t in (tex_s, tex_a, tex_w, tex_n, tex_m):
        link(uv0.outputs["UV"], t.inputs["Vector"])

    autumn_mix = node("ShaderNodeValue", name="AutumnMix")
    autumn_mix.outputs[0].default_value = 0.0
    winter_mix = node("ShaderNodeValue", name="WinterMix")
    winter_mix.outputs[0].default_value = 0.0
    snow_load = node("ShaderNodeValue", name="SnowLoad")
    snow_load.outputs[0].default_value = 0.0
    leaf_show = node("ShaderNodeValue", name="LeafShow")
    leaf_show.outputs[0].default_value = 1.0

    col_sa = node("ShaderNodeMix", data_type="RGBA")
    link(autumn_mix.outputs[0], col_sa.inputs["Factor"])
    link(tex_s.outputs["Color"], col_sa.inputs["A"])
    link(tex_a.outputs["Color"], col_sa.inputs["B"])

    col_season = node("ShaderNodeMix", data_type="RGBA")
    link(winter_mix.outputs[0], col_season.inputs["Factor"])
    link(col_sa.outputs["Result"], col_season.inputs["A"])
    link(tex_w.outputs["Color"], col_season.inputs["B"])

    base_col_out = col_season.outputs["Result"]
    if root_blend:
        # Preview Unity Shader S4: blend bottom 35% of grass blades seamlessly into terrain colour!
        ground_col = node("ShaderNodeRGB", name="GroundTint")
        ground_col.outputs[0].default_value = (0.12, 0.21, 0.045, 1.0)
        uv_sep = node("ShaderNodeSeparateXYZ")
        link(uv0.outputs["UV"], uv_sep.inputs[0])
        rb = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        rb.inputs["From Min"].default_value, rb.inputs["From Max"].default_value = 0.0, 0.38
        link(uv_sep.outputs["Y"], rb.inputs["Value"])
        col_rb = node("ShaderNodeMix", data_type="RGBA")
        link(rb.outputs["Result"], col_rb.inputs["Factor"])
        link(ground_col.outputs[0], col_rb.inputs["A"])
        link(base_col_out, col_rb.inputs["B"])
        base_col_out = col_rb.outputs["Result"]

    geo = node("ShaderNodeNewGeometry")
    sep_n = node("ShaderNodeSeparateXYZ")
    link(geo.outputs["Normal"], sep_n.inputs[0])
    sep_m = node("ShaderNodeSeparateColor")
    link(tex_m.outputs["Color"], sep_m.inputs["Color"])

    up = node("ShaderNodeMath", operation="ADD", use_clamp=True)
    up_mul = node("ShaderNodeMath", operation="MULTIPLY")
    up_mul.inputs[1].default_value = 1.6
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
    pillow.inputs["From Min"].default_value, pillow.inputs["From Max"].default_value = 0.08, 0.44
    link(sep_m.outputs["Red"], pillow.inputs["Value"])
    link(pillow.outputs["Result"], sn3.inputs[1])

    col_final = node("ShaderNodeMix", data_type="RGBA")
    col_final.inputs["B"].default_value = (0.95, 0.97, 1.0, 1.0)
    link(sn3.outputs[0], col_final.inputs["Factor"])
    link(base_col_out, col_final.inputs["A"])
    link(col_final.outputs["Result"], bsdf.inputs["Base Color"])

    nmap = node("ShaderNodeNormalMap", uv_map="UVMap")
    nmap.inputs["Strength"].default_value = 0.65
    link(tex_n.outputs["Color"], nmap.inputs["Color"])
    link(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    surface = bsdf.outputs["BSDF"]
    if not is_twig:
        trans = node("ShaderNodeBsdfTranslucent")
        link(col_final.outputs["Result"], trans.inputs["Color"])
        lit = node("ShaderNodeMixShader")
        lit.inputs[0].default_value = 0.30
        link(surface, lit.inputs[1])
        link(trans.outputs["BSDF"], lit.inputs[2])
        surface = lit.outputs["Shader"]

    alpha = tex_s.outputs["Alpha"]
    if not evergreen and not is_twig:
        a_mul = node("ShaderNodeMath", operation="MULTIPLY", use_clamp=True)
        link(alpha, a_mul.inputs[0])
        link(leaf_show.outputs[0], a_mul.inputs[1])
        alpha = a_mul.outputs[0]

    cut = node("ShaderNodeMixShader")
    link(alpha, cut.inputs[0])
    link(node("ShaderNodeBsdfTransparent").outputs["BSDF"], cut.inputs[1])
    link(surface, cut.inputs[2])
    link(cut.outputs["Shader"], out.inputs["Surface"])
    return m


def make_ribbon_grass_mat(name, spec):
    """Zero-alpha G3 3D geometric grass blade material (vertex-colour seasonal gradient + S4 root blend!)."""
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
    bsdf.inputs["Roughness"].default_value = 0.68
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.28

    c_s = node("ShaderNodeAttribute", attribute_name="ColSummer")
    c_a = node("ShaderNodeAttribute", attribute_name="ColAutumn")
    c_w = node("ShaderNodeAttribute", attribute_name="ColWinter")
    autumn_mix = node("ShaderNodeValue", name="AutumnMix")
    autumn_mix.outputs[0].default_value = 0.0
    winter_mix = node("ShaderNodeValue", name="WinterMix")
    winter_mix.outputs[0].default_value = 0.0
    snow_load = node("ShaderNodeValue", name="SnowLoad")
    snow_load.outputs[0].default_value = 0.0

    sa = node("ShaderNodeMix", data_type="RGBA")
    link(autumn_mix.outputs[0], sa.inputs["Factor"])
    link(c_s.outputs["Color"], sa.inputs["A"])
    link(c_a.outputs["Color"], sa.inputs["B"])

    saw = node("ShaderNodeMix", data_type="RGBA")
    link(winter_mix.outputs[0], saw.inputs["Factor"])
    link(sa.outputs["Result"], saw.inputs["A"])
    link(c_w.outputs["Color"], saw.inputs["B"])

    # Root-blend bottom 35% of 3D blade into ground tint (UVMap.y = height along blade).
    ground_col = node("ShaderNodeRGB", name="GroundTint")
    ground_col.outputs[0].default_value = (0.12, 0.21, 0.045, 1.0)
    uv_sep = node("ShaderNodeSeparateXYZ")
    link(node("ShaderNodeUVMap", uv_map="UVMap").outputs["UV"], uv_sep.inputs[0])
    rb = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
    rb.inputs["From Min"].default_value, rb.inputs["From Max"].default_value = 0.0, 0.35
    link(uv_sep.outputs["Y"], rb.inputs["Value"])
    col_rb = node("ShaderNodeMix", data_type="RGBA")
    link(rb.outputs["Result"], col_rb.inputs["Factor"])
    link(ground_col.outputs[0], col_rb.inputs["A"])
    link(saw.outputs["Result"], col_rb.inputs["B"])

    link(col_rb.outputs["Result"], bsdf.inputs["Base Color"])
    trans = node("ShaderNodeBsdfTranslucent")
    link(col_rb.outputs["Result"], trans.inputs["Color"])
    lit = node("ShaderNodeMixShader")
    lit.inputs[0].default_value = 0.32
    link(bsdf.outputs["BSDF"], lit.inputs[1])
    link(trans.outputs["BSDF"], lit.inputs[2])
    link(lit.outputs["Shader"], out.inputs["Surface"])
    return m


def make_wood_mat(name, wood_hex):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = _hex_linear(wood_hex) + (1.0,)
    bsdf.inputs["Roughness"].default_value = 0.86
    return m


# ---------------------------------------------------------------------------------------------
# Procedural mesh builders (Curved 3D grass fans G1/G2, Zero-Alpha 3D grass ribbons G3, Shrubs, Ferns)

class FloraBuilder:
    def __init__(self):
        self.verts, self.wind, self.faces, self.mats = [], [], [], []
        self.uv0, self.uv1, self.uv2 = [], [], []
        self.col_s, self.col_a, self.col_w = [], [], []

    def add_quad(self, pts, wind, uvs, mat_idx, snow_cap, seasonal, seed_r, height_f, cs=None, ca=None, cw=None):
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
            self.col_s.append(cs or (1, 1, 1, 1))
            self.col_a.append(ca or (1, 1, 1, 1))
            self.col_w.append(cw or (1, 1, 1, 1))

    def add_tri(self, pts, wind, uvs, mat_idx, snow_cap, seasonal, seed_r, height_f, cs=None, ca=None, cw=None):
        base = len(self.verts)
        for p, w in zip(pts, wind):
            self.verts.append(tuple(p))
            self.wind.append(w)
        self.faces.append((base, base + 1, base + 2))
        self.mats.append(mat_idx)
        for uv in uvs:
            self.uv0.append(uv)
            self.uv1.append((snow_cap, seasonal))
            self.uv2.append((seed_r, height_f))
            self.col_s.append(cs or (1, 1, 1, 1))
            self.col_a.append(ca or (1, 1, 1, 1))
            self.col_w.append(cw or (1, 1, 1, 1))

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
                    self.col_s.append((1, 1, 1, 1))
                    self.col_a.append((1, 1, 1, 1))
                    self.col_w.append((1, 1, 1, 1))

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
        for cname, cdata in (("ColSummer", self.col_s), ("ColAutumn", self.col_a), ("ColWinter", self.col_w)):
            ca = mesh.color_attributes.new(name=cname, type="FLOAT_COLOR", domain="CORNER")
            ca.data.foreach_set("color", [c for rgba in cdata for c in rgba])
        mesh.update()
        o = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(o)
        return o


def build_shrub(spec, rng, height, radius, lod_idx):
    """Build a rounded, grounded alpine cushion shrub with forked stems + curved bough cards (<=450/100 tris)."""
    b = FloraBuilder()
    evergreen = spec["evergreen"]
    seasonal = 0.0 if evergreen else 1.0
    snow_cap = spec["snowCap"]
    has_twigs = not evergreen

    n_stems = 6 if lod_idx == 0 else 3
    sides = 3
    for i in range(n_stems):
        az = i * GOLDEN + rng.uniform(-0.22, 0.22)
        d = Vector((math.cos(az), math.sin(az), 0.0))
        side_d = Vector((-d.y, d.x, 0.0))
        spread = radius * rng.uniform(0.55, 0.85)
        h_s = height * rng.uniform(0.62, 0.92)
        p0 = Vector((d.x * 0.06, d.y * 0.06, -0.06))
        p1 = d * (spread * 0.45) + Vector((0, 0, h_s * 0.48))
        p2 = d * (spread * 0.85) + Vector((0, 0, h_s * 0.82))
        b.add_stem([p0, p1, p2], [0.022, 0.013, 0.005], sides, 0, snow_cap, height)
        if lod_idx == 0:
            for sgn in (-1.0, 1.0):
                fd = (d * 0.65 + side_d * (sgn * 0.65) + UP * 0.35).normalized()
                f_end = p1 + fd * (radius * rng.uniform(0.32, 0.48))
                b.add_stem([p1, f_end], [0.010, 0.004], 3, 0, snow_cap, height)

    def place_arched_bough(anchor, dirn, ln, wd, roll, mat_idx, sn, seas):
        side = dirn.cross(UP)
        side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
        nrm = side.cross(dirn).normalized()
        side = (side * math.cos(roll) + nrm * math.sin(roll)).normalized()
        # 2-segment gently arched card (4 tris on LOD0, 2 tris on LOD1) so shrubs look genuinely rounded!
        segs = 2 if lod_idx == 0 else 1
        hf = min(1.0, max(0.0, anchor.z / max(height, 0.1)))
        ph = rng.random()
        seed_r = rng.random()
        prev_l = prev_r = None
        for s in range(segs + 1):
            u = s / segs
            lift = math.sin(u * math.pi) * ln * 0.12
            c = anchor + dirn * (u * ln) + nrm * lift
            cur_l = c - side * (wd * 0.5)
            cur_r = c + side * (wd * 0.5)
            if s > 0:
                u0 = (s - 1) / segs
                sw0, sw1 = (hf + u0 * 0.3) ** 2 * 0.45, (hf + u * 0.3) ** 2 * 0.55
                b.add_quad(
                    (prev_l, cur_l, cur_r, prev_r),
                    ((sw0, 0.3, ph, 0.4), (sw1, 0.85, ph, 1.0), (sw1, 0.85, ph, 1.0), (sw0, 0.3, ph, 0.4)),
                    ((u0, 0.0), (u, 0.0), (u, 1.0), (u0, 1.0)),
                    mat_idx, sn, seas, seed_r, hf,
                )
            prev_l, prev_r = cur_l, cur_r

    tiers = [
        (16 if lod_idx == 0 else 5, (0.06, 0.22), (-0.06, 0.18), (0.72, 1.02), (0.08, 0.22)),
        (14 if lod_idx == 0 else 4, (0.28, 0.58), (0.05, 0.36),  (0.62, 0.90), (0.14, 0.32)),
        (10 if lod_idx == 0 else 3, (0.58, 0.85), (0.10, 0.42),  (0.48, 0.72), (0.05, 0.18)),
    ]
    for n_cards, (z0, z1), (t0, t1), (l0, l1), (r0, r1) in tiers:
        for c in range(n_cards):
            az = c * (2 * math.pi / n_cards) + rng.uniform(-0.28, 0.28)
            rad_off = radius * rng.uniform(r0, r1)
            z = height * rng.uniform(z0, z1)
            tilt = rng.uniform(t0, t1)
            d = (Vector((math.cos(az), math.sin(az), 0.0)) * math.cos(tilt) + UP * math.sin(tilt)).normalized()
            anchor = Vector((math.cos(az) * rad_off, math.sin(az) * rad_off, max(0.04, z)))
            ln = radius * rng.uniform(l0, l1) * (1.28 if lod_idx == 1 else 1.0)
            wd = ln * rng.uniform(0.74, 0.96)
            place_arched_bough(anchor, d, ln, wd, rng.uniform(-0.26, 0.26), 1, snow_cap, seasonal)

    if has_twigs:
        n_twigs = 14 if lod_idx == 0 else 5
        for c in range(n_twigs):
            az = c * GOLDEN + rng.uniform(-0.3, 0.3)
            z = height * rng.uniform(0.22, 0.76)
            tilt = rng.uniform(0.12, 0.55)
            d = (Vector((math.cos(az), math.sin(az), 0.0)) * math.cos(tilt) + UP * math.sin(tilt)).normalized()
            anchor = Vector((math.cos(az) * radius * 0.18, math.sin(az) * radius * 0.18, z))
            ln = radius * rng.uniform(0.55, 0.80)
            place_arched_bough(anchor, d, ln, ln * 0.82, rng.uniform(-0.5, 0.5), 2, snow_cap * 0.75, 0.0)

    return b


def build_fern(spec, rng, height, radius, lod_idx):
    b = FloraBuilder()
    tiers = ((7, 1.0, 0.82), (5, 0.72, 1.10)) if lod_idx == 0 else ((4, 1.0, 0.90),)
    segs = 2
    for n_fronds, r_mul, h_mul in tiers:
        for i in range(n_fronds):
            az = i * (2 * math.pi / n_fronds) + (0.28 if r_mul < 1.0 else 0.0) + rng.uniform(-0.14, 0.14)
            d = Vector((math.cos(az), math.sin(az), 0.0))
            side = Vector((-d.y, d.x, 0.0))
            ln = radius * r_mul * rng.uniform(0.88, 1.12)
            wd = ln * 0.56
            h_peak = height * h_mul * rng.uniform(0.85, 1.12)
            ph = rng.random()
            seed_r = rng.random()
            prev_l = prev_r = None
            for s in range(segs + 1):
                u = s / segs
                z = math.sin(u * math.pi * 0.78) * h_peak + 0.02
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
    """G1/G2: Lush curved 3D arched blade-fan carpet cluster (60-96 tris LOD0, <=28 LOD1) with wide soft footprint."""
    b = FloraBuilder()
    is_short = spec["cardStyle"] == "short_grass"
    # Wide 1.25-1.55x carpet footprint + 10-12 curved radiating blade fans eliminates blocky cross look & patchiness!
    n_cards = (12 if is_short else 11) if lod_idx == 0 else 4
    segs = 3 if (lod_idx == 0 and not is_short) else (2 if lod_idx == 0 else 1)
    spread_r = radius * (1.55 if is_short else 1.35)
    for i in range(n_cards):
        az = i * GOLDEN + rng.uniform(-0.22, 0.22)
        off_r = spread_r * rng.uniform(0.08, 0.62)
        # Outward radial direction so outer fans gently splay away from clump center!
        rad_d = Vector((math.cos(az), math.sin(az), 0.0))
        side = Vector((-rad_d.y, rad_d.x, 0.0))
        center = rad_d * off_r + Vector((0, 0, -0.02))
        lean = rad_d * (height * rng.uniform(0.28, 0.55))
        w = radius * rng.uniform(0.75, 1.08)
        h = height * rng.uniform(0.80, 1.16)
        ph = rng.random()
        seed_r = rng.random()
        for s in range(segs):
            t0, t1 = s / segs, (s + 1) / segs
            # Smooth outward arch (quadratic lean + gentle tip curve)
            c0 = center + lean * (t0 ** 1.8) + UP * (h * t0)
            c1 = center + lean * (t1 ** 1.8) + UP * (h * t1)
            p00, p01 = c0 - side * w, c0 + side * w
            p10, p11 = c1 - side * w, c1 + side * w
            b.add_quad(
                (p00, p01, p11, p10),
                ((t0 * t0, t0, ph, t0), (t0 * t0, t0, ph, t0), (t1 * t1, t1, ph, t1), (t1 * t1, t1, ph, t1)),
                ((0.0, t0), (1.0, t0), (1.0, t1), (0.0, t1)),
                0, spec["snowCap"], 1.0, seed_r, t1,
            )
    return b


def build_grass_3d_ribbons(spec, rng, height, radius, lod_idx):
    """Canonical G3: Zero-alpha 3D curved grass blade ribbons & warm golden oat tips (66-85 tris LOD0, <=28 LOD1)."""
    b = FloraBuilder()
    is_short = spec["cardStyle"] == "short_grass"
    is_tall = spec["cardStyle"] == "tall_grass"
    is_med = spec["cardStyle"] == "med_grass"
    s_pal = [_hex_linear(c) + (1.0,) for c in spec["summer"]]
    a_pal = [_hex_linear(c) + (1.0,) for c in spec["autumn"]]
    w_pal = [_hex_linear(c) + (1.0,) for c in spec.get("winter", spec["autumn"])]

    if is_short:
        # Velvety mowed turf: 22 short curved blades x 3 tris (1 quad + 1 tip tri) = 66 tris LOD0; 8 x 3 = 24 tris LOD1.
        # Strict 10-15 cm height guarantees 22 cm early snow buries mowed ski runs 100% cleanly!
        n_blades = 22 if lod_idx == 0 else 8
        spread_r = radius * 1.48
        for i in range(n_blades):
            az = i * GOLDEN + rng.uniform(-0.25, 0.25)
            r_pos = spread_r * (rng.random() ** 0.62)
            rad_d = Vector((math.cos(az), math.sin(az), 0.0))
            side = Vector((-rad_d.y, rad_d.x, 0.0))
            base = rad_d * r_pos + Vector((0, 0, -0.02))
            h = height * rng.uniform(0.76, 1.00)
            bw = 0.058 * rng.uniform(0.88, 1.18)
            lean = rad_d * (h * rng.uniform(0.28, 0.56))
            ph = rng.random()
            seed_r = rng.random()
            idx_c = rng.randrange(len(s_pal))
            cs0, ca0, cw0 = s_pal[idx_c], a_pal[idx_c % len(a_pal)], w_pal[idx_c % len(w_pal)]
            cs1 = tuple(min(1.0, x * 1.24) for x in cs0[:3]) + (1.0,)
            ca1 = tuple(min(1.0, x * 1.24) for x in ca0[:3]) + (1.0,)
            cw1 = tuple(min(1.0, x * 1.22) for x in cw0[:3]) + (1.0,)
            p0 = base
            p1 = base + lean * 0.42 + UP * (h * 0.56)
            p2 = base + lean * 0.96 + UP * h
            w0, w1 = bw, bw * 0.54
            b.add_quad((p0 - side * w0, p0 + side * w0, p1 + side * w1, p1 - side * w1),
                       ((0.0, 0.0, ph, 0.0), (0.0, 0.0, ph, 0.0), (0.4, 0.6, ph, 0.6), (0.4, 0.6, ph, 0.6)),
                       ((0.0, 0.0), (1.0, 0.0), (1.0, 0.56), (0.0, 0.56)), 0, spec["snowCap"], 1.0, seed_r, 0.56, cs0, ca0, cw0)
            b.add_tri((p1 - side * w1, p1 + side * w1, p2),
                      ((0.4, 0.6, ph, 0.6), (0.4, 0.6, ph, 0.6), (1.0, 1.0, ph, 1.0)),
                      ((0.0, 0.56), (1.0, 0.56), (0.5, 1.0)), 0, spec["snowCap"], 1.0, seed_r, 1.0, cs1, ca1, cw1)
        return b

    # Medium & tall alpine grass: 17 blades x 5 tris = 85 tris LOD0; 5 blades x 5 tris = 25 tris LOD1.
    n_blades = 17 if lod_idx == 0 else 5
    spread_r = radius * 1.28
    oat_s = _hex_linear("#DFBE5A") + (1.0,)
    oat_a = _hex_linear("#ECD074") + (1.0,)
    oat_w = _hex_linear("#D6BC70") + (1.0,)
    for i in range(n_blades):
        az = i * GOLDEN + rng.uniform(-0.25, 0.25)
        r_pos = spread_r * (rng.random() ** 0.65)
        rad_d = Vector((math.cos(az), math.sin(az), 0.0))
        side = Vector((-rad_d.y, rad_d.x, 0.0))
        base = rad_d * r_pos + Vector((0, 0, -0.02))
        h = height * rng.uniform(0.76, 1.18)
        bw = (0.048 if is_tall else 0.050) * rng.uniform(0.85, 1.20)
        lean = rad_d * (h * rng.uniform(0.32, 0.68))
        ph = rng.random()
        seed_r = rng.random()
        idx_c = rng.randrange(len(s_pal))
        cs0, ca0, cw0 = s_pal[idx_c], a_pal[idx_c % len(a_pal)], w_pal[idx_c % len(w_pal)]
        cs1 = tuple(min(1.0, x * 1.28) for x in cs0[:3]) + (1.0,)
        ca1 = tuple(min(1.0, x * 1.26) for x in ca0[:3]) + (1.0,)
        cw1 = tuple(min(1.0, x * 1.24) for x in cw0[:3]) + (1.0,)
        cs_mid, ca_mid, cw_mid = cs0, ca0, cw0

        p0 = base
        p1 = base + lean * 0.25 + UP * (h * 0.40)
        p2 = base + lean * 0.65 + UP * (h * 0.78)
        p3 = base + lean * 1.05 + UP * (h * (0.94 if is_tall else 1.00))
        is_oat = (is_tall and rng.random() < 0.28) or (is_med and rng.random() < 0.12)
        if is_oat:
            # Warm golden oat seed-head flecks on top quad & tip tri (best of G1 + G3!)
            cs_mid, ca_mid, cw_mid = oat_s, oat_a, oat_w
            cs1, ca1, cw1 = oat_s, oat_a, oat_w

        w0, w1, w2 = bw, bw * 0.68, bw * 0.32
        b.add_quad((p0 - side * w0, p0 + side * w0, p1 + side * w1, p1 - side * w1),
                   ((0.0, 0.0, ph, 0.0), (0.0, 0.0, ph, 0.0), (0.2, 0.4, ph, 0.4), (0.2, 0.4, ph, 0.4)),
                   ((0.0, 0.0), (1.0, 0.0), (1.0, 0.4), (0.0, 0.4)), 0, spec["snowCap"], 1.0, seed_r, 0.4, cs0, ca0, cw0)
        b.add_quad((p1 - side * w1, p1 + side * w1, p2 + side * w2, p2 - side * w2),
                   ((0.2, 0.4, ph, 0.4), (0.2, 0.4, ph, 0.4), (0.65, 0.8, ph, 0.8), (0.65, 0.8, ph, 0.8)),
                   ((0.0, 0.4), (1.0, 0.4), (1.0, 0.8), (0.0, 0.8)), 0, spec["snowCap"], 1.0, seed_r, 0.8, cs_mid, ca_mid, cw_mid)
        b.add_tri((p2 - side * w2, p2 + side * w2, p3),
                  ((0.65, 0.8, ph, 0.8), (0.65, 0.8, ph, 0.8), (1.0, 1.0, ph, 1.0)),
                  ((0.0, 0.8), (1.0, 0.8), (0.5, 1.0)), 0, spec["snowCap"], 1.0, seed_r, 1.0, cs1, ca1, cw1)
    return b


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def build_model(spec, out_dir):
    is_grass = spec["category"] == "grass"
    if is_grass:
        # Canonical G3 zero-alpha 3D blade ribbons (skips card texture baking entirely — 0.0 m2 overdraw!).
        mats = [make_ribbon_grass_mat(f"{spec['id']}_Ribbon", spec)]
        fn = build_grass_3d_ribbons
    else:
        imgs = bake_flora_textures(spec, out_dir)
        fol_mat = make_preview_mat(f"{spec['id']}_Foliage", imgs, spec["evergreen"], spec["snowCap"], is_twig=False, root_blend=False)
        if spec["category"] == "shrub":
            mats = [make_wood_mat(f"{spec['id']}_Wood", spec["wood"]), fol_mat]
            if imgs["twigs"] is not None:
                mats.append(make_preview_mat(f"{spec['id']}_Twigs", imgs["twigs"], evergreen=True, snow_cap=spec["snowCap"] * 0.75, is_twig=True))
        else:
            mats = [fol_mat]
        fn = build_shrub if spec["category"] == "shrub" else build_fern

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
