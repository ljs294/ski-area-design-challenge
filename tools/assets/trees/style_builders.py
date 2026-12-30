"""Gate 1 Rev 2 Style Shootout builders for Trees & Shrubs: Style A, Style B (Hybrid), Style C (Cozy Diorama Sculpted).

  Style A ("Alpine Postcard"):
      Curved 6-tri arched feathery boughs (1024px airy needle/leaf cards) + dynamic 3D sculpted snow-cushion
      micro-caps resting atop upper conifer whorls.

  Style B ("Hybrid Sculpted-Tycoon"):
      Softly beveled 3D sculpted evergreen bough-tier volumes & rounded maple leaf-cloud cores (echoing T3 4 cm
      building bevels & painted-facet skiers) FRINGED around the outer perimeter with crisp feathery 1024px needle/
      leaf-tip cards + thick pillowy 3D snow blankets draped on upper shelves.

  Style C ("Cozy Diorama Sculpted — Zero Alpha"):
      Pure layered low-poly 3D overlapping conifer bough skirts + sculpted pillowy 3D snow blankets + layered 3D
      sculpted maple foliage puffs (with warm/cool painted facet tone variation matching SkierFigure; bare 3D
      branches + frosted twigs in winter). Zero alpha-tested foliage cards -> zero alpha overdraw and zero shimmer!
"""
import math
import random
import zlib

import bpy
import bmesh
from mathutils import Matrix, Vector

import build_trees as bt


def _hex_lin(h):
    return tuple((int(h[i:i + 2], 16) / 255.0) ** 2.2 for i in (1, 3, 5))


def _sculpted_foliage_mat(name, summer_hexes, autumn_hexes=None, is_conifer=True):
    """Cozy painterly sculpted 3D foliage material with vertex-colour facet tone, subtle noise relief & snow cap."""
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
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
    bsdf.inputs["Roughness"].default_value = 0.72
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.24

    # Per-puff/bough painted facet tone stored in Color attribute "Tone" (0.78..1.24).
    col_s = node("ShaderNodeAttribute", attribute_name="ColSummer")
    col_a = node("ShaderNodeAttribute", attribute_name="ColAutumn")
    autumn_mix = node("ShaderNodeValue", name="ColourMix")
    autumn_mix.outputs[0].default_value = 0.0
    snow_load = node("ShaderNodeValue", name="SnowLoad")
    snow_load.outputs[0].default_value = 1.0 if is_conifer else 0.0
    leaf_show = node("ShaderNodeValue", name="LeafShow")
    leaf_show.outputs[0].default_value = 1.0
    tint = node("ShaderNodeValue", name="Tint")
    tint.outputs[0].default_value = 0.0

    season_col = node("ShaderNodeMix", data_type="RGBA")
    link(autumn_mix.outputs[0], season_col.inputs["Factor"])
    link(col_s.outputs["Color"], season_col.inputs["A"])
    link(col_a.outputs["Color"], season_col.inputs["B"])

    # Fine 3D procedural needle/leaf bump texture so sculpted shells catch sunlit micro-sparkle (never plastic!).
    tex_coord = node("ShaderNodeTexCoord")
    noise = node("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 22.0 if is_conifer else 14.0
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.65
    link(tex_coord.outputs["Object"], noise.inputs["Vector"])

    # Subtle micro-value variation from noise.
    var = node("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
    var.inputs["Factor"].default_value = 0.24
    ramp_v = node("ShaderNodeMapRange")
    ramp_v.inputs["From Min"].default_value, ramp_v.inputs["From Max"].default_value = 0.2, 0.8
    ramp_v.inputs["To Min"].default_value, ramp_v.inputs["To Max"].default_value = 0.78, 1.18
    link(noise.outputs["Fac"], ramp_v.inputs["Value"])
    link(season_col.outputs["Result"], var.inputs["A"])
    link(ramp_v.outputs["Result"], var.inputs["B"])

    bump = node("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.35 if is_conifer else 0.25
    bump.inputs["Distance"].default_value = 0.04
    link(noise.outputs["Fac"], bump.inputs["Height"])
    link(bump.outputs["Normal"], bsdf.inputs["Normal"])

    # Pillowy snow resting smoothly on upward-facing surfaces (AS5 v2).
    geo = node("ShaderNodeNewGeometry")
    sep_n = node("ShaderNodeSeparateXYZ")
    link(geo.outputs["Normal"], sep_n.inputs[0])
    # Break snow edge organically with 3D noise so snow never ends on a straight ruler line.
    n_edge = node("ShaderNodeMath", operation="ADD")
    n_mul = node("ShaderNodeMath", operation="MULTIPLY")
    n_mul.inputs[1].default_value = 0.28
    link(noise.outputs["Fac"], n_mul.inputs[0])
    link(sep_n.outputs["Z"], n_edge.inputs[0])
    link(n_mul.outputs[0], n_edge.inputs[1])

    sn_ramp = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
    sn_ramp.inputs["From Min"].default_value, sn_ramp.inputs["From Max"].default_value = 0.42, 0.74
    link(n_edge.outputs[0], sn_ramp.inputs["Value"])

    sn_amt = node("ShaderNodeMath", operation="MULTIPLY", use_clamp=True)
    link(sn_ramp.outputs["Result"], sn_amt.inputs[0])
    link(snow_load.outputs[0], sn_amt.inputs[1])

    col_final = node("ShaderNodeMix", data_type="RGBA")
    col_final.inputs["B"].default_value = (0.96, 0.98, 1.0, 1.0)
    link(sn_amt.outputs[0], col_final.inputs["Factor"])
    link(var.outputs["Result"], col_final.inputs["A"])
    link(col_final.outputs["Result"], bsdf.inputs["Base Color"])

    trans = node("ShaderNodeBsdfTranslucent")
    link(col_final.outputs["Result"], trans.inputs["Color"])
    lit = node("ShaderNodeMixShader")
    lit.inputs[0].default_value = 0.24
    link(bsdf.outputs["BSDF"], lit.inputs[1])
    link(trans.outputs["BSDF"], lit.inputs[2])
    surface = lit.outputs["Shader"]

    if not is_conifer:
        # Hide sculpted broadleaf puffs cleanly in winter (LeafShow == 0) so bare 3D limbs & twigs shine!
        hide = node("ShaderNodeMixShader")
        link(leaf_show.outputs[0], hide.inputs[0])
        link(node("ShaderNodeBsdfTransparent").outputs["BSDF"], hide.inputs[1])
        link(surface, hide.inputs[2])
        surface = hide.outputs["Shader"]

    link(surface, out.inputs["Surface"])
    return m


def _snow_cushion_mat(name="SnowCushion3D"):
    """Creamy, sunlit, softly sparkling 3D snow-cushion material that vanishes cleanly in summer (SnowLoad == 0)."""
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    link = nt.links.new

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.96, 0.98, 1.0, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.48
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.32
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.12

    snow_load = nt.nodes.new("ShaderNodeValue")
    snow_load.name = "SnowLoad"
    snow_load.outputs[0].default_value = 1.0

    # Fade cushion out completely when SnowLoad < 0.2 (summer/autumn).
    vis = nt.nodes.new("ShaderNodeMapRange")
    vis.inputs["From Min"].default_value, vis.inputs["From Max"].default_value = 0.15, 0.40
    vis.clamp = True
    link(snow_load.outputs[0], vis.inputs["Value"])

    mix = nt.nodes.new("ShaderNodeMixShader")
    link(vis.outputs["Result"], mix.inputs[0])
    link(nt.nodes.new("ShaderNodeBsdfTransparent").outputs["BSDF"], mix.inputs[1])
    link(bsdf.outputs["BSDF"], mix.inputs[2])
    link(mix.outputs["Shader"], out.inputs["Surface"])
    return m


def _add_cushion_cap(bm, center, direction, length, width, thickness, mat_idx, col_s_layer, col_a_layer):
    """Add a softly rounded, pillowy 3D snow cushion (16 tris) sitting atop a conifer bough."""
    d = direction.normalized()
    side = d.cross(Vector((0, 0, 1)))
    side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
    up = side.cross(d).normalized()
    # 5-ring lozenge dome (flat bottom, puffy rounded top).
    ring_pts = []
    n_rad = 6
    for k in range(n_rad):
        a = 2 * math.pi * k / n_rad
        u_local = math.cos(a) * (length * 0.5)
        v_local = math.sin(a) * (width * 0.5)
        ring_pts.append(center + d * u_local + side * v_local)
    top_p = center + up * thickness
    bot_p = center - up * (thickness * 0.22)

    vs = [bm.verts.new(p) for p in ring_pts]
    vt = bm.verts.new(top_p)
    vb = bm.verts.new(bot_p)
    # Mid bevel ring for pillowy rounded shoulder!
    mid_vs = [bm.verts.new(p.lerp(top_p, 0.55) + up * (thickness * 0.28)) for p in ring_pts]
    for k in range(n_rad):
        kn = (k + 1) % n_rad
        for fverts in ((vs[k], vs[kn], mid_vs[kn], mid_vs[k]), (mid_vs[k], mid_vs[kn], vt), (vs[kn], vs[k], vb)):
            try:
                f = bm.faces.new(fverts)
                f.material_index = mat_idx
                f.smooth = True
                for lp in f.loops:
                    lp[col_s_layer] = (0.96, 0.98, 1.0, 1.0)
                    lp[col_a_layer] = (0.96, 0.98, 1.0, 1.0)
            except ValueError:
                pass


def _add_sculpted_bough_lobe(bm, base, d_horiz, length, width, thickness, droop, mat_idx, col_s, col_a, col_s_layer, col_a_layer):
    """Add a sculpted, softly beveled 3D evergreen bough lobe (drooping alpine shelf catching light & snow!)."""
    d = d_horiz.normalized()
    side = Vector((-d.y, d.x, 0.0))
    up = Vector((0.0, 0.0, 1.0))

    # 3 cross-sections along bough + pointed feathered 3D tip (clean faceted silhouette).
    profile = [
        (0.05, width * 0.42, thickness * 0.65, 0.0),
        (0.45, width * 0.60, thickness * 0.95, -droop * 0.25),
        (0.80, width * 0.36, thickness * 0.55, -droop * 0.72),
    ]
    rings = []
    for u, hw, ht, dz in profile:
        c = base + d * (u * length) + up * dz
        # 5-point diamond/arch cross-section: crisp bottom shadow, softly domed snow-catching top!
        pts = [
            c - side * hw,
            c - side * (hw * 0.45) + up * (ht * 0.85),
            c + up * ht,
            c + side * (hw * 0.45) + up * (ht * 0.85),
            c + side * hw,
            c - up * (ht * 0.35),
        ]
        rings.append([bm.verts.new(p) for p in pts])
    tip = bm.verts.new(base + d * length + up * (-droop))
    root = bm.verts.new(base)

    n = len(rings[0])
    # Connect rings
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = True
            for lp in f.loops:
                lp[col_s_layer] = col_s
                lp[col_a_layer] = col_a
    # Cap root & pointed tip
    for k in range(n):
        kn = (k + 1) % n
        for fv in ((root, rings[0][kn], rings[0][k]), (rings[-1][k], rings[-1][kn], tip)):
            f = bm.faces.new(fv)
            f.material_index = mat_idx
            f.smooth = True
            for lp in f.loops:
                lp[col_s_layer] = col_s
                lp[col_a_layer] = col_a


def _add_sculpted_puff(bm, center, radius, mat_idx, col_s, col_a, col_s_layer, col_a_layer, rng, subdiv=1):
    """Add a cozy sculpted organic 3D foliage cloud puff (faceted icosphere squashed & jittered gently)."""
    res = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    verts = res["verts"]
    sx, sy, sz = rng.uniform(0.95, 1.25), rng.uniform(0.95, 1.25), rng.uniform(0.70, 0.92)
    rot_z = rng.uniform(0, 6.28)
    cz, sz_r = math.cos(rot_z), math.sin(rot_z)
    for v in verts:
        p = v.co
        # Soft organic bumpiness so puffs feel like sculpted botanical clouds, not identical balls.
        j = 1.0 + 0.14 * math.sin(p.x * 5.0 + p.y * 4.0) * math.cos(p.z * 5.0)
        x = p.x * sx * j
        y = p.y * sy * j
        z = p.z * sz * j
        v.co = center + Vector((x * cz - y * sz_r, x * sz_r + y * cz, z))
    vset = set(verts)
    for f in bm.faces:
        if f.verts[0] in vset:
            f.material_index = mat_idx
            f.smooth = True
            # Subtle top-bright / underside-rich shading baked into vertex color!
            nz = f.normal.z
            k = 0.80 + 0.34 * max(0.0, min(1.0, nz * 0.5 + 0.5))
            cs = tuple(min(1.0, c * k) for c in col_s[:3]) + (1.0,)
            ca = tuple(min(1.0, c * k) for c in col_a[:3]) + (1.0,)
            for lp in f.loops:
                lp[col_s_layer] = cs
                lp[col_a_layer] = ca


def _attach_bm_to_obj(obj, bm, extra_mats):
    """Merge extra bmesh geometry (sculpted cores / snow cushions) into an existing tree object cleanly."""
    base_mat_count = len(obj.data.materials)
    for m in extra_mats:
        obj.data.materials.append(m)
    tmp_mesh = bpy.data.meshes.new(obj.name + "_extra")
    bm.to_mesh(tmp_mesh)
    bm.free()
    # Shift material indices in tmp_mesh by base_mat_count
    if base_mat_count > 0:
        for p in tmp_mesh.polygons:
            p.material_index += base_mat_count
    # Merge via bmesh
    merged = bmesh.new()
    merged.from_mesh(obj.data)
    # Ensure ColSummer/ColAutumn exist on merged
    merged.from_mesh(tmp_mesh)
    merged.to_mesh(obj.data)
    merged.free()
    bpy.data.meshes.remove(tmp_mesh)
    obj.data.update()


def build_conifer_styled(sp, seed, height, near_mats, style_id="A"):
    """Build Engelmann spruce or Subalpine fir in Style A (Alpine Postcard), B (Hybrid), or C (Cozy Sculpted)."""
    rng = random.Random(seed)
    sid = sp["id"]
    snow_mat = _snow_cushion_mat()
    pal_lin = [_hex_lin(c) for c in sp["foliage"]]
    # Warm lush T3 alpine emerald tones
    pal_warm = [
        (min(1.0, r * 1.18), min(1.0, g * 1.28), min(1.0, b * 1.10), 1.0)
        for (r, g, b) in pal_lin
    ]

    if style_id == "A":
        # Style A: Curved 6-tri feathery boughs (build_conifer) + 3D snow-cushion micro-caps on major upper whorls!
        mb = bt.build_conifer(sp, random.Random(seed), bt.LODS[0], height)
        obj = mb.to_object(f"{sid}_styleA", near_mats)
        bm = bmesh.new()
        cs = bm.loops.layers.color.new("ColSummer")
        ca = bm.loops.layers.color.new("ColAutumn")
        crown_base = sp["crownBase"] * height
        r_max = sp["crownRadius"] * height
        z = crown_base + 0.6
        k = 0
        while z < height - 1.4:
            h = (z - crown_base) / max(1.0, height - crown_base)
            r = r_max * max(0.0, 1 - h) ** sp["crownExponent"]
            n_caps = max(3, int(5 * (1.0 - 0.45 * h)))
            for j in range(n_caps):
                az = k * bt.GOLDEN + j * 2 * math.pi / n_caps + rng.uniform(-0.2, 0.2)
                d = Vector((math.cos(az), math.sin(az), 0.0))
                ln = max(0.45, r * rng.uniform(0.55, 0.85))
                pos = d * (ln * 0.55) + Vector((0, 0, z - sp["droop"] * ln * 0.15 + 0.12))
                _add_cushion_cap(bm, pos, d, ln * 0.72, ln * 0.46, 0.11 + 0.08 * (1.0 - h), 0, cs, ca)
            z += sp["whorlSpacing"] * 1.9
            k += 1
        _attach_bm_to_obj(obj, bm, [snow_mat])
        return obj

    if style_id == "B":
        # Style B (Hybrid Sculpted-Tycoon): Sculpted beveled 3D evergreen bough volumes fringed with feathery 1024px
        # needle-tip cards + thick pillowy 3D snow cushions!
        sp_fringe = dict(sp, spraysPerMetre=sp["spraysPerMetre"] * 0.68, whorlSpacing=sp["whorlSpacing"] * 1.15)
        mb = bt.build_conifer(sp_fringe, random.Random(seed), bt.LODS[0], height)
        obj = mb.to_object(f"{sid}_styleB", near_mats)

        sculpt_mat = _sculpted_foliage_mat(f"{sid}_SculptB", sp["foliage"], is_conifer=True)
        bm = bmesh.new()
        cs = bm.loops.layers.color.new("ColSummer")
        ca = bm.loops.layers.color.new("ColAutumn")
        crown_base = sp["crownBase"] * height
        r_max = sp["crownRadius"] * height * 0.96
        z = crown_base + 0.3
        k = 0
        while z < height - 0.8:
            h = (z - crown_base) / max(1.0, height - crown_base)
            r = r_max * max(0.0, 1 - h) ** (sp["crownExponent"] * 0.95) * (0.65 + 0.35 * bt.smoothstep(0.0, 0.08, h))
            n_lobes = max(4, int(6 - 2 * h))
            for j in range(n_lobes):
                az = k * bt.GOLDEN + j * 2 * math.pi / n_lobes + rng.uniform(-0.22, 0.22)
                d = Vector((math.cos(az), math.sin(az), 0.0))
                ln = max(0.32, r * rng.uniform(0.78, 1.05))
                col = rng.choice(pal_warm)
                # Slightly brighter warm-emerald tips toward upper crown.
                boost = 0.88 + 0.26 * h
                c_mod = tuple(min(1.0, c * boost) for c in col[:3]) + (1.0,)
                _add_sculpted_bough_lobe(bm, Vector((0, 0, z)), d, ln, ln * 0.56, 0.20 + 0.16 * (1 - h),
                                         sp["droop"] * ln * 0.65, 0, c_mod, c_mod, cs, ca)
                if h < 0.90 and j % 2 == 0:
                    pos = d * (ln * 0.46) + Vector((0, 0, z + 0.16 + 0.10 * (1 - h) - sp["droop"] * ln * 0.18))
                    _add_cushion_cap(bm, pos, d, ln * 0.68, ln * 0.48, 0.15 + 0.10 * (1 - h), 1, cs, ca)
            z += sp["whorlSpacing"] * 1.65
            k += 1
        _attach_bm_to_obj(obj, bm, [sculpt_mat, snow_mat])
        return obj

    # Style C (Cozy Diorama Sculpted — ZERO ALPHA CARDS!): Pure layered beveled 3D evergreen bough skirts + snow pillows.
    mb = bt.MeshBuilder()
    trunk_r = sp["trunkRadius"] * height * 1.15
    zs, amounts, (lobes, lph) = bt.trunk_rings(sp, bt.LODS[0], height, trunk_r, [height * i / 10 for i in range(1, 11)], f"{sid}:{height:.4f}")
    tpts = [Vector((0, 0, z)) for z in zs]
    mb.tube(tpts, [trunk_r * max(0.0, 1 - max(z, 0.0) / height) ** 1.05 + 0.015 for z in zs], 10,
            [(min(1.0, max(0.0, z / height)) ** 2, 0.0, 0.0, 0.0) for z in zs], snow_scale=0.3, flare=(amounts, lobes, lph))
    obj = mb.to_object(f"{sid}_styleC", [near_mats[0]])

    sculpt_mat = _sculpted_foliage_mat(f"{sid}_SculptC", sp["foliage"], is_conifer=True)
    bm = bmesh.new()
    cs = bm.loops.layers.color.new("ColSummer")
    ca = bm.loops.layers.color.new("ColAutumn")
    crown_base = sp["crownBase"] * height
    r_max = sp["crownRadius"] * height * 1.08
    z = crown_base + 0.25
    k = 0
    while z < height - 0.5:
        h = (z - crown_base) / max(1.0, height - crown_base)
        r = r_max * max(0.0, 1 - h) ** (sp["crownExponent"] * 0.92) * (0.68 + 0.32 * bt.smoothstep(0.0, 0.08, h))
        n_lobes = max(4, int(7 - 2.5 * h))
        for j in range(n_lobes):
            az = k * bt.GOLDEN + j * 2 * math.pi / n_lobes + rng.uniform(-0.18, 0.18)
            d = Vector((math.cos(az), math.sin(az), 0.0))
            ln = max(0.28, r * rng.uniform(0.84, 1.12))
            col = rng.choice(pal_warm)
            boost = 0.85 + 0.30 * h + rng.uniform(-0.07, 0.07)
            c_mod = tuple(min(1.0, c * boost) for c in col[:3]) + (1.0,)
            _add_sculpted_bough_lobe(bm, Vector((0, 0, z)), d, ln, ln * 0.68, 0.26 + 0.20 * (1 - h),
                                     sp["droop"] * ln * 0.72, 0, c_mod, c_mod, cs, ca)
            if h < 0.92:
                pos = d * (ln * 0.44) + Vector((0, 0, z + 0.20 + 0.12 * (1 - h) - sp["droop"] * ln * 0.20))
                _add_cushion_cap(bm, pos, d, ln * 0.74, ln * 0.52, 0.17 + 0.10 * (1 - h), 1, cs, ca)
        z += sp["whorlSpacing"] * 1.38
        k += 1
    # Pointed sculpted spire cap at top
    _add_sculpted_bough_lobe(bm, Vector((0, 0, height - 0.8)), Vector((0.05, 0.0, 1.0)), 0.95, 0.42, 0.24, 0.0, 0,
                             pal_warm[-1], pal_warm[-1], cs, ca)
    _attach_bm_to_obj(obj, bm, [sculpt_mat, snow_mat])
    return obj


def build_deciduous_styled(sp, seed, height, mats, style_id="A"):
    """Build Sugar Maple in Style A (cupped 3D leaves), B (Hybrid clouds + leaf fringe), or C (Cozy sculpted puffs)."""
    rng = random.Random(seed)
    sid = sp["id"]
    sum_pal = [(min(1.0, r * 1.15), min(1.0, g * 1.20), min(1.0, b * 1.08), 1.0) for (r, g, b) in (_hex_lin(c) for c in sp["summer"])]
    aut_pal = [(min(1.0, r * 1.16), min(1.0, g * 1.14), min(1.0, b * 1.06), 1.0) for (r, g, b) in (_hex_lin(c) for c in sp["autumn"])]

    if style_id == "A":
        mb = bt.build_deciduous(sp, random.Random(seed), bt.LODS[0], height)
        return mb.to_object(f"{sid}_styleA", mats)

    # Both Style B and Style C build the clean central-leader 3D woody skeleton + winter twigs first!
    mb = bt.build_deciduous(sp, random.Random(seed), bt.LODS[0], height)
    if style_id == "C":
        # Strip alpha leaf cards (keep bark + crisp 3D winter twigs!) and replace with pure sculpted 3D foliage puffs!
        keep_faces = [i for i, m in enumerate(mb.mats) if m in (bt.BARK, bt.TWIGS)]
        leaf_centers = []
        loop_offsets = []
        cur_off = 0
        for f in mb.faces:
            loop_offsets.append(cur_off)
            cur_off += len(f)
        for i, m in enumerate(mb.mats):
            if m in (bt.FOLIAGE, bt.KEPT) and i % 4 == 0:
                vs = [Vector(mb.verts[vi]) for vi in mb.faces[i]]
                leaf_centers.append(sum(vs, Vector((0, 0, 0))) / len(vs))
        # Rebuild mb with only bark + twigs
        mb_clean = bt.MeshBuilder()
        vmap = {}
        for fi in keep_faces:
            f = mb.faces[fi]
            new_idx = []
            for vi in f:
                if vi not in vmap:
                    vmap[vi] = mb_clean.vert(Vector(mb.verts[vi]), mb.wind[vi])
                new_idx.append(vmap[vi])
            loop_start = loop_offsets[fi]
            n = len(f)
            mb_clean.faces.append(tuple(new_idx))
            mb_clean.mats.append(mb.mats[fi])
            mb_clean.uv0.extend(mb.uv0[loop_start:loop_start + n])
            mb_clean.data.extend(mb.data[loop_start:loop_start + n])
            mb_clean.season.extend(mb.season[loop_start:loop_start + n])
        obj = mb_clean.to_object(f"{sid}_styleC", mats)
    else:
        # Style B (Hybrid): keep all fringed leaf cards AND nest cozy sculpted foliage clouds inside the dome!
        leaf_centers = []
        for i, m in enumerate(mb.mats):
            if m in (bt.FOLIAGE, bt.KEPT) and i % 7 == 0:
                vs = [Vector(mb.verts[vi]) for vi in mb.faces[i]]
                leaf_centers.append(sum(vs, Vector((0, 0, 0))) / len(vs))
        obj = mb.to_object(f"{sid}_styleB", mats)

    # Cluster leaf centers via spatial grid so we place ~38-55 rich overlapping sculpted puffs cleanly!
    grid = {}
    cell = 1.85 if style_id == "C" else 2.25
    for p in leaf_centers:
        key = (int(p.x // cell), int(p.y // cell), int(p.z // cell))
        grid.setdefault(key, []).append(p)
    puff_mat = _sculpted_foliage_mat(f"{sid}_Puff_{style_id}", sp["summer"], sp["autumn"], is_conifer=False)
    bm = bmesh.new()
    cs = bm.loops.layers.color.new("ColSummer")
    ca = bm.loops.layers.color.new("ColAutumn")
    for pts in grid.values():
        c = sum(pts, Vector((0, 0, 0))) / len(pts)
        rad = rng.uniform(1.35, 2.05) if style_id == "C" else rng.uniform(1.05, 1.55)
        col_s = rng.choice(sum_pal)
        col_a = rng.choice(aut_pal)
        _add_sculpted_puff(bm, c, rad, 0, col_s, col_a, cs, ca, rng, subdiv=2 if style_id == "C" else 1)
    _attach_bm_to_obj(obj, bm, [puff_mat])
    return obj


def build_juniper_styled(spec, seed, height, radius, style_a_mats, style_id="A"):
    """Build Western Alpine Juniper in Style A (feathery 1024px juniper sprays), B (hybrid sculpted+feathery), or C (zero-alpha cushion)."""
    import build_flora as bf

    rng = random.Random(seed)
    sid = spec["id"]
    snow_mat = _snow_cushion_mat()
    pal_lin = [_hex_lin(c) for c in spec["summer"]]
    pal_warm = [
        (min(1.0, r * 1.18), min(1.0, g * 1.26), min(1.0, b * 1.14), 1.0)
        for (r, g, b) in pal_lin
    ]

    if style_id == "A":
        mb = bf.build_shrub(spec, random.Random(seed), height, radius, 0)
        obj = mb.to_object(f"{sid}_styleA", style_a_mats)
        bm = bmesh.new()
        cs = bm.loops.layers.color.new("ColSummer")
        ca = bm.loops.layers.color.new("ColAutumn")
        for k in range(5):
            az = k * bt.GOLDEN + rng.uniform(-0.2, 0.2)
            d = Vector((math.cos(az), math.sin(az), 0.0))
            pos = d * (radius * rng.uniform(0.22, 0.55)) + Vector((0, 0, height * rng.uniform(0.62, 0.88)))
            _add_cushion_cap(bm, pos, d, radius * 0.55, radius * 0.40, 0.09, 0, cs, ca)
        _attach_bm_to_obj(obj, bm, [snow_mat])
        return obj

    sculpt_mat = _sculpted_foliage_mat(f"{sid}_Sculpt_{style_id}", spec["summer"], is_conifer=True)
    if style_id == "B":
        # Hybrid: feathery juniper sprays + sculpted cushion core + snow pillow
        mb = bf.build_shrub(spec, random.Random(seed), height, radius, 1)  # lighter card fringe
        obj = mb.to_object(f"{sid}_styleB", style_a_mats)
        bm = bmesh.new()
        cs = bm.loops.layers.color.new("ColSummer")
        ca = bm.loops.layers.color.new("ColAutumn")
        for tier_z, n_l, r_scale in ((0.22, 7, 0.92), (0.50, 6, 0.72), (0.76, 4, 0.46)):
            for j in range(n_l):
                az = j * (2 * math.pi / n_l) + tier_z * 2.5 + rng.uniform(-0.25, 0.25)
                d = Vector((math.cos(az), math.sin(az), 0.0))
                ln = radius * r_scale * rng.uniform(0.82, 1.08)
                col = rng.choice(pal_warm)
                boost = 0.88 + 0.24 * tier_z
                c_mod = tuple(min(1.0, c * boost) for c in col[:3]) + (1.0,)
                _add_sculpted_bough_lobe(bm, Vector((0, 0, height * tier_z)), d, ln, ln * 0.62, 0.14, 0.08, 0, c_mod, c_mod, cs, ca)
                if tier_z >= 0.45 and j % 2 == 0:
                    pos = d * (ln * 0.45) + Vector((0, 0, height * tier_z + 0.12))
                    _add_cushion_cap(bm, pos, d, ln * 0.65, ln * 0.46, 0.10, 1, cs, ca)
        _attach_bm_to_obj(obj, bm, [sculpt_mat, snow_mat])
        return obj

    # Style C: Zero-alpha sculpted alpine juniper cushion with radiating evergreen bough lobes + snow pillows!
    mb = bf.FloraBuilder()
    for i in range(6):
        az = i * bt.GOLDEN + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(az), math.sin(az), 0.0))
        p0 = Vector((d.x * 0.05, d.y * 0.05, -0.05))
        p1 = d * (radius * 0.40) + Vector((0, 0, height * 0.35))
        p2 = d * (radius * 0.72) + Vector((0, 0, height * 0.60))
        mb.add_stem([p0, p1, p2], [0.024, 0.014, 0.006], 4, 0, spec["snowCap"], height)
    obj = mb.to_object(f"{sid}_styleC", [style_a_mats[0]])
    bm = bmesh.new()
    cs = bm.loops.layers.color.new("ColSummer")
    ca = bm.loops.layers.color.new("ColAutumn")
    for tier_z, n_l, r_scale in ((0.16, 9, 1.05), (0.42, 7, 0.84), (0.68, 5, 0.56)):
        for j in range(n_l):
            az = j * (2 * math.pi / n_l) + tier_z * 3.1 + rng.uniform(-0.22, 0.22)
            d = Vector((math.cos(az), math.sin(az), 0.0))
            ln = radius * r_scale * rng.uniform(0.84, 1.10)
            col = rng.choice(pal_warm)
            boost = 0.86 + 0.28 * tier_z + rng.uniform(-0.06, 0.06)
            c_mod = tuple(min(1.0, c * boost) for c in col[:3]) + (1.0,)
            _add_sculpted_bough_lobe(bm, Vector((0, 0, height * tier_z)), d, ln, ln * 0.68, 0.16, 0.09, 0, c_mod, c_mod, cs, ca)
            if tier_z >= 0.40:
                pos = d * (ln * 0.42) + Vector((0, 0, height * tier_z + 0.13))
                _add_cushion_cap(bm, pos, d, ln * 0.70, ln * 0.50, 0.11, 1, cs, ca)
    _attach_bm_to_obj(obj, bm, [sculpt_mat, snow_mat])
    return obj
