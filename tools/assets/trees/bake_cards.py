"""3D-modeled & Cycles-baked foliage cards and organic bark for T3 tycoon trees (Phase 1).

Replaces flat 2D numpy sprites with real 3D conifer twigs (curved woody shoots, radially pitched 3D needles,
buds/cones), 3D deciduous leaf sprigs (curled multi-lobed leaves on petioles), and 3D-displaced bark slabs,
rendered orthogonally in an isolated Blender scene (OptiX/CUDA on Colab GPU).

Outputs per foliage card (512x512 by default, branch running along +u with spine at v = 0.5):
  albedo  RGBA float32 (sRGB display): richly shaded 3D needles/leaves with baked micro-AO & dilated edges
  normal  RGBA float32 (linear): tangent-space normal map (R=0.5+0.5*nx, G=0.5+0.5*ny, B=0.5+0.5*nz)
  mask    RGBA float32 (linear): R = pillowy upper-bough snow accumulation depth (AS5 v2),
                                 G = subsurface/translucency thickness, B = micro-AO, A = 1.0
"""
import math
import os
import random
import tempfile

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector


def _hex_linear(h):
    return tuple((int(h[i:i + 2], 16) / 255.0) ** 2.2 for i in (1, 3, 5))


def _hex_srgb(h):
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (1, 3, 5)], np.float32)


def _dilate_rgba(img, alpha_mask, passes=10):
    """Push opaque RGB values outward into transparent pixels so mipmaps never pull black/grey fringes."""
    out = img.copy()
    valid = alpha_mask > 0.05
    if not valid.any() or valid.all():
        return out
    rgb = out[..., :3].copy()
    for _ in range(passes):
        need = ~valid
        if not need.any():
            break
        acc = np.zeros_like(rgb)
        cnt = np.zeros(valid.shape, np.float32)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
            sv = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
            sr = np.roll(np.roll(rgb, dy, axis=0), dx, axis=1)
            # Prevent wrap-around bleed across opposite borders.
            if dy == 1:
                sv[0, :] = False
            elif dy == -1:
                sv[-1, :] = False
            if dx == 1:
                sv[:, 0] = False
            elif dx == -1:
                sv[:, -1] = False
            w = sv.astype(np.float32)
            acc += sr * w[..., None]
            cnt += w
        fill = need & (cnt > 0)
        if not fill.any():
            break
        rgb[fill] = acc[fill] / cnt[fill, None]
        valid[fill] = True
    out[..., :3] = rgb
    return out


def _box_blur(a, radius=4, passes=2):
    """Separable box blur for smooth pillowy snow cushions on 2D float arrays."""
    out = a.astype(np.float32, copy=True)
    k = 2 * radius + 1
    for _ in range(passes):
        p = np.pad(out, ((0, 0), (radius, radius)), mode="edge")
        cs = np.cumsum(np.pad(p, ((0, 0), (1, 0))), axis=1)
        out = (cs[:, k:] - cs[:, :-k]) / k
        p = np.pad(out, ((radius, radius), (0, 0)), mode="edge")
        cs = np.cumsum(np.pad(p, ((1, 0), (0, 0))), axis=0)
        out = (cs[k:, :] - cs[:-k, :]) / k
    return out


def _setup_bake_scene(size, samples=24):
    """Create an isolated Cycles scene for fast orthographic card baking on GPU."""
    prev_scene = bpy.context.window.scene if bpy.context.window else bpy.context.scene
    sc = bpy.data.scenes.new("CardBakeScene")
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("CUDA", "OPTIX"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            gpus = [d for d in prefs.devices if d.type == kind]
            if gpus:
                for d in prefs.devices:
                    d.use = d.type == kind
                sc.cycles.device = "GPU"
                break
        except TypeError:
            continue
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    sc.cycles.max_bounces = 4
    sc.cycles.diffuse_bounces = 2
    sc.cycles.transparent_max_bounces = 8
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    sc.view_settings.exposure = 0.0

    world = bpy.data.worlds.new("BakeWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.86, 0.90, 0.94, 1.0)
    bg.inputs["Strength"].default_value = 0.92
    sc.world = world

    # Soft top-front key sun so needles/leaves have crisp micro-relief without harsh shadows.
    sun_d = bpy.data.lights.new("BakeSun", "SUN")
    sun_d.energy = 1.65
    sun_d.angle = math.radians(28.0)
    sun_d.color = (1.0, 0.98, 0.94)
    sun_o = bpy.data.objects.new("BakeSun", sun_d)
    sun_o.rotation_euler = (math.radians(22), math.radians(14), math.radians(-20))
    sc.collection.objects.link(sun_o)

    cam_d = bpy.data.cameras.new("BakeCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 1.0
    cam_d.clip_start = 0.01
    cam_d.clip_end = 10.0
    cam_o = bpy.data.objects.new("BakeCam", cam_d)
    cam_o.location = (0.5, 0.5, 2.0)
    cam_o.rotation_euler = (0.0, 0.0, 0.0)
    sc.collection.objects.link(cam_o)
    sc.camera = cam_o
    return sc, prev_scene


def _render_scene_rgba(sc, tmp_path):
    """Render sc to tmp_path and return float32 RGBA array (row 0 = top)."""
    sc.render.filepath = tmp_path
    bpy.ops.render.render(write_still=True, scene=sc.name)
    img = bpy.data.images.load(tmp_path, check_existing=False)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)[::-1].copy()


def _normal_override_mat():
    """Emission shader mapping world-space normal (-1..1) -> tangent-space RGB (0..1) for +Z ortho camera."""
    m = bpy.data.materials.new("BakeNormalOverride")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    # Convert world normal to RGB = n * 0.5 + 0.5. Since camera looks down -Z with +X=U and +Y=V,
    # world (X, Y, Z) is already tangent space (T=+X, B=+Y, N=+Z).
    vm = nt.nodes.new("ShaderNodeVectorMath")
    vm.operation = "SCALE"
    vm.inputs["Scale"].default_value = 0.5
    va = nt.nodes.new("ShaderNodeVectorMath")
    va.operation = "ADD"
    va.inputs[1].default_value = (0.5, 0.5, 0.5)
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(geo.outputs["Normal"], vm.inputs[0])
    nt.links.new(vm.outputs["Vector"], va.inputs[0])
    nt.links.new(va.outputs["Vector"], em.inputs["Color"])
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    return m


def _data_override_mat():
    """Emission shader baking R=height (0..1 above z=0), G=translucency (from vcol 'BakeData'.g), B=AO."""
    m = bpy.data.materials.new("BakeDataOverride")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep_p = nt.nodes.new("ShaderNodeSeparateXYZ")
    mr_z = nt.nodes.new("ShaderNodeMapRange")
    mr_z.inputs["From Min"].default_value = -0.04
    mr_z.inputs["From Max"].default_value = 0.14
    mr_z.clamp = True

    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "BakeData"
    sep_a = nt.nodes.new("ShaderNodeSeparateColor")

    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.14

    comb = nt.nodes.new("ShaderNodeCombineColor")
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")

    nt.links.new(geo.outputs["Position"], sep_p.inputs[0])
    nt.links.new(sep_p.outputs["Z"], mr_z.inputs["Value"])
    nt.links.new(attr.outputs["Color"], sep_a.inputs[0])
    nt.links.new(mr_z.outputs["Result"], comb.inputs["Red"])
    nt.links.new(sep_a.outputs["Green"], comb.inputs["Green"])
    nt.links.new(ao.outputs["AO"], comb.inputs["Blue"])
    nt.links.new(comb.outputs["Color"], em.inputs["Color"])
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    return m


def _make_pbr_mat(name, base_col_attr="Col", roughness=0.58, sss=0.18):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = base_col_attr
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.12
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.55
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = sss
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(attr.outputs["Color"], mix.inputs["A"])
    nt.links.new(ao.outputs["AO"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return m


def _add_tube(bm, col_layer, data_layer, pts, radii, sides, col_rgba, trans=0.15):
    """Append a tapered 3D woody shoot or stem to bmesh."""
    rings = []
    for i, (p, r) in enumerate(zip(pts, radii)):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((0, 1, 0))
        u = t.cross(up).normalized()
        v = t.cross(u).normalized()
        ring = []
        for k in range(sides):
            a = 2.0 * math.pi * k / sides
            ring.append(bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * max(r, 1e-4)))
        rings.append(ring)
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for k in range(sides):
            kn = (k + 1) % sides
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = True
            for lp in f.loops:
                lp[col_layer] = col_rgba
                lp[data_layer] = (0.0, trans, 1.0, 1.0)


def _add_needle(bm, col_layer, data_layer, base, direction, length, width, arch, col_base, col_tip, trans=0.88):
    """Append a 3D pitched, slightly arched conifer needle prism (6 verts, 4 faces) for lush normal relief."""
    d = direction.normalized()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.92 else Vector((1, 0, 0))
    side = d.cross(up).normalized()
    nrm = side.cross(d).normalized()
    mid = base + d * (length * 0.52) + nrm * arch
    tip = base + d * length + nrm * (arch * 0.3)
    ridge = nrm * (width * 0.42)
    bL = bm.verts.new(base - side * (width * 0.45))
    bR = bm.verts.new(base + side * (width * 0.45))
    mL = bm.verts.new(mid - side * (width * 0.55))
    mC = bm.verts.new(mid + ridge)
    mR = bm.verts.new(mid + side * (width * 0.55))
    tV = bm.verts.new(tip)
    c_mid = tuple(0.45 * a + 0.55 * b for a, b in zip(col_base, col_tip))
    tris = [
        ((bL, mC, mL), (col_base, c_mid, c_mid)),
        ((bL, bR, mC), (col_base, col_base, c_mid)),
        ((bR, mR, mC), (col_base, c_mid, c_mid)),
        ((mL, mC, tV), (c_mid, c_mid, col_tip)),
        ((mC, mR, tV), (c_mid, c_mid, col_tip)),
    ]
    for vs, cols in tris:
        try:
            f = bm.faces.new(vs)
        except ValueError:
            continue
        f.smooth = True
        for lp, c in zip(f.loops, cols):
            lp[col_layer] = c
            lp[data_layer] = (1.0, trans, 1.0, 1.0)


def _add_conifer_shoot(bm, col_layer, data_layer, rng, start, end, radius, palette, nlen, nwid, sweep, pitch_std, density, sheen=None):
    """Build a 3D woody shoot dressed with dense radially pitched needles."""
    seg = end - start
    length = seg.length
    if length < 0.01:
        return
    d = seg.normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-4:
        side = Vector((0, 1, 0))
    else:
        side.normalize()
    up = side.cross(d).normalized()
    # Slight organic bow along the shoot.
    bow = (rng.uniform(-0.015, 0.015) * side + Vector((0, 0, rng.uniform(0.005, 0.025)))) * length
    pts = [start, start + seg * 0.5 + bow, end]
    wood_col = (0.14, 0.085, 0.05, 1.0)
    _add_tube(bm, col_layer, data_layer, pts, [radius, radius * 0.65, radius * 0.25], 5, wood_col, trans=0.12)

    count = max(8, int(length * density))
    for i in range(count):
        t = (i + rng.uniform(0.1, 0.9)) / count
        p = (1 - t) ** 2 * pts[0] + 2 * (1 - t) * t * pts[1] + t ** 2 * pts[2]
        taper = (1.0 - 0.52 * t ** 1.6) * (0.65 + 0.35 * min(1.0, t * 5.0))
        for sgn in (-1.0, 1.0):
            # Pair needles on left/right + upper/lower bottle-brush fullness for thick tycoon boughs.
            for layer in (0, 1):
                roll = sgn * (sweep + rng.uniform(-0.22, 0.22))
                lift = rng.gauss(0.32 if layer == 0 else 0.72, pitch_std)
                nd = (d * math.cos(abs(roll)) + side * (sgn * math.sin(abs(roll))) + up * lift).normalized()
                base_c = list(rng.choice(palette))
                # Warm brighter sunlit tips (T3 AS3 v2); optional silver-fir underside sheen.
                if sheen and rng.random() < sheen[0]:
                    tip_c = [min(1.0, c * 1.35 + 0.12) for c in base_c]
                else:
                    tip_c = [min(1.0, c * (1.28 + rng.uniform(-0.08, 0.14))) for c in base_c]
                base_c = [c * rng.uniform(0.72, 0.92) for c in base_c]
                ln = nlen * taper * rng.uniform(0.82, 1.18) * (0.88 if layer == 1 else 1.0)
                wd = nwid * rng.uniform(0.88, 1.15)
                _add_needle(bm, col_layer, data_layer, p, nd, ln, wd, ln * 0.10,
                            tuple(base_c) + (1.0,), tuple(tip_c) + (1.0,), trans=0.86)


def _build_conifer_mesh(style, colours, seed, cluster=False, sheen=None):
    """Build a dense, sculptural 3D conifer spray (or full branch cluster) in [0,1]x[0,1] card space."""
    rng = random.Random(seed + (101 if cluster else 0))
    palette = [_hex_linear(c) for c in colours]
    # Lift saturation & warmth slightly for T3 tycoon readability (AS3 v2).
    t3_pal = []
    for r, g, b in palette:
        m = (r + g + b) / 3.0
        t3_pal.append((
            min(1.0, max(0.0, m + (r - m) * 1.18) * 1.06),
            min(1.0, max(0.0, m + (g - m) * 1.22) * 1.12),
            min(1.0, max(0.0, m + (b - m) * 1.14) * 1.02),
        ))
    palette = t3_pal

    # Style tuning: needle length, width, sweep angle, pitch variation, density.
    cfg = {
        "fir":       (0.095, 0.019, 0.78, 0.24, 155),
        "spruce":    (0.088, 0.018, 0.68, 0.34, 175),
        "douglas":   (0.098, 0.017, 0.72, 0.28, 160),
        "pine":      (0.145, 0.015, 0.58, 0.36, 130),
        "hemlock":   (0.075, 0.016, 0.85, 0.22, 185),
        "silverfir": (0.092, 0.019, 0.82, 0.20, 165),
        "lacy":      (0.072, 0.015, 0.88, 0.20, 190),
        "noble":     (0.088, 0.020, 0.66, 0.32, 170),
        "whitepine": (0.140, 0.014, 0.56, 0.32, 140),
    }.get(style, (0.092, 0.018, 0.74, 0.28, 165))
    nlen, nwid, sweep, pstd, dens = cfg

    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    # Main central bough along +X (U) at Y = 0.5 (V = 0.5).
    main_start = Vector((0.02, 0.50, 0.02))
    main_end = Vector((0.94, 0.50, 0.06))
    _add_conifer_shoot(bm, col_layer, data_layer, rng, main_start, main_end,
                       0.016 if cluster else 0.013, palette, nlen, nwid, sweep, pstd, dens, sheen)

    # Secondary lateral shoots fanning across V (more tiers for full cluster cards).
    n_pairs = 7 if cluster else 5
    for i in range(n_pairs):
        u = 0.10 + (0.76 * i / max(1, n_pairs - 1)) + rng.uniform(-0.025, 0.025)
        span = (0.39 if cluster else 0.36) * math.sin(math.pi * min(1.0, (u + 0.08) * 0.94)) ** 0.72
        for sgn in (-1.0, 1.0):
            ang = sgn * rng.uniform(0.55, 0.82)
            p0 = Vector((u, 0.50, 0.025 + 0.03 * u))
            p1 = p0 + Vector((math.cos(ang) * span * 0.85, math.sin(ang) * span, rng.uniform(0.01, 0.04)))
            p1.x = min(0.95, max(0.06, p1.x))
            p1.y = min(0.94, max(0.06, p1.y))
            _add_conifer_shoot(bm, col_layer, data_layer, rng, p0, p1, 0.008, palette,
                               nlen * 0.88, nwid * 0.95, sweep, pstd, dens * 0.92, sheen)
            if cluster and span > 0.20:
                # Sub-twigs off lateral shoots for dense LOD1/2 branch clusters.
                mid = p0.lerp(p1, 0.52)
                for sub_sgn in (-1.0, 1.0):
                    sa = ang + sub_sgn * 0.52
                    sl = span * 0.45
                    p2 = mid + Vector((math.cos(sa) * sl, math.sin(sa) * sl, 0.015))
                    p2.x = min(0.95, max(0.06, p2.x))
                    p2.y = min(0.94, max(0.06, p2.y))
                    _add_conifer_shoot(bm, col_layer, data_layer, rng, mid, p2, 0.005, palette,
                                       nlen * 0.72, nwid * 0.88, sweep, pstd, dens * 0.8, sheen)

    mesh = bpy.data.meshes.new("ConiferCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _add_leaf(bm, col_layer, data_layer, base, angle, size, shape, col_mid, col_edge, lift_z=0.04):
    """Build a curved 3D leaf blade with central crease and multi-lobe outline (maple/birch/aspen/oak/etc.)."""
    ca, sa = math.cos(angle), math.sin(angle)
    fwd = Vector((ca, sa, 0.0))
    side = Vector((-sa, ca, 0.0))
    up = Vector((0.0, 0.0, 1.0))

    # Petiole + outline profile in (u along leaf 0..1, v half-width).
    if shape == "maple":
        # 5-lobed palmate maple leaf silhouette.
        outline = [
            (0.00, 0.00), (0.14, 0.24), (0.28, 0.48), (0.36, 0.30),
            (0.56, 0.56), (0.64, 0.34), (0.86, 0.26), (1.00, 0.00),
        ]
    elif shape == "oak":
        outline = [
            (0.00, 0.00), (0.18, 0.22), (0.32, 0.40), (0.45, 0.26),
            (0.62, 0.46), (0.76, 0.28), (0.90, 0.22), (1.00, 0.00),
        ]
    elif shape == "aspen":
        outline = [(0.00, 0.00), (0.20, 0.38), (0.48, 0.46), (0.76, 0.34), (1.00, 0.00)]
    else:  # birch, beech, cherry, shrub
        outline = [(0.00, 0.00), (0.20, 0.24), (0.46, 0.36), (0.74, 0.26), (1.00, 0.00)]

    # Build left and right halves around a gently arched central midrib for real 3D normal curvature.
    centre_vs = []
    left_vs = []
    right_vs = []
    for u, vw in outline:
        arch = math.sin(u * math.pi) * size * 0.14 + u * lift_z * 0.4
        cup = vw * size * 0.18  # leaf edges curl gently upward for crisp sun catching
        pc = base + fwd * (u * size) + up * arch
        cv = bm.verts.new(pc)
        centre_vs.append(cv)
        if vw > 1e-4:
            left_vs.append(bm.verts.new(pc - side * (vw * size) + up * cup))
            right_vs.append(bm.verts.new(pc + side * (vw * size) + up * cup))
        else:
            left_vs.append(cv)
            right_vs.append(cv)

    for i in range(len(outline) - 1):
        for side_vs in (left_vs, right_vs):
            v0, v1 = centre_vs[i], centre_vs[i + 1]
            s0, s1 = side_vs[i], side_vs[i + 1]
            verts = [v0, v1, s1] if s0 == v0 else ([v0, v1, s0] if s1 == v1 else [v0, v1, s1, s0])
            if side_vs is left_vs:
                verts = list(reversed(verts))
            try:
                f = bm.faces.new(verts)
            except ValueError:
                continue
            f.smooth = True
            for lp in f.loops:
                is_mid = lp.vert in (v0, v1)
                lp[col_layer] = col_mid if is_mid else col_edge
                lp[data_layer] = (0.85, 0.72 if is_mid else 0.94, 1.0, 1.0)


def _build_leaf_sprig_mesh(shape, colours, seed, twig_hex):
    """Build a rich 3D deciduous twig + overlapping curled leaf cluster in [0,1]x[0,1] card space."""
    rng = random.Random(seed)
    palette = [_hex_linear(c) for c in colours]
    t3_pal = []
    for r, g, b in palette:
        m = (r + g + b) / 3.0
        t3_pal.append((
            min(1.0, max(0.0, m + (r - m) * 1.15) * 1.08),
            min(1.0, max(0.0, m + (g - m) * 1.18) * 1.10),
            min(1.0, max(0.0, m + (b - m) * 1.12) * 1.04),
        ))
    palette = t3_pal
    twig_col = _hex_linear(twig_hex) + (1.0,)

    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    # Main forked woody twig along +U at V = 0.5.
    p0 = Vector((0.03, 0.50, 0.01))
    p1 = Vector((0.46, 0.50 + rng.uniform(-0.04, 0.04), 0.025))
    p2 = Vector((0.86, 0.50 + rng.uniform(-0.05, 0.05), 0.04))
    _add_tube(bm, col_layer, data_layer, [p0, p1, p2], [0.011, 0.007, 0.003], 5, twig_col, trans=0.10)

    anchors = [p1, p2]
    for sgn in (-1.0, 1.0):
        for u in (0.28, 0.56):
            st = p0.lerp(p2, u)
            ang = sgn * rng.uniform(0.55, 0.95)
            ln = rng.uniform(0.24, 0.34)
            ed = st + Vector((math.cos(ang) * ln, math.sin(ang) * ln, 0.02))
            ed.x = min(0.90, max(0.08, ed.x))
            ed.y = min(0.88, max(0.12, ed.y))
            _add_tube(bm, col_layer, data_layer, [st, ed], [0.006, 0.003], 4, twig_col, trans=0.10)
            anchors.append(st.lerp(ed, 0.55))
            anchors.append(ed)

    # Cluster 18-24 overlapping 3D leaves with varied Z height & tilt for rich normal depth.
    leaf_size = 0.25 if shape in ("maple", "oak") else 0.19
    for a in anchors:
        n_leaves = 4 if shape in ("maple", "oak") else 5
        for _ in range(n_leaves):
            ang = rng.uniform(-math.pi, math.pi)
            off = Vector((rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08), rng.uniform(0.00, 0.05)))
            pos = a + off
            pos.x = min(0.82, max(0.12, pos.x))
            pos.y = min(0.82, max(0.18, pos.y))
            c = rng.choice(palette)
            c_mid = tuple(x * rng.uniform(0.80, 0.94) for x in c) + (1.0,)
            c_edge = tuple(min(1.0, x * rng.uniform(1.05, 1.24)) for x in c) + (1.0,)
            _add_leaf(bm, col_layer, data_layer, pos, ang, leaf_size * rng.uniform(0.78, 1.22),
                      shape, c_mid, c_edge, lift_z=rng.uniform(0.02, 0.07))

    mesh = bpy.data.meshes.new("LeafCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _bake_card_maps(mesh, size, samples=20, is_conifer=True):
    """Render albedo+alpha, tangent normal, and pillowy snow/thickness/AO mask from a 3D card mesh."""
    sc, prev = _setup_bake_scene(size, samples=samples)
    obj = bpy.data.objects.new("CardObj", mesh)
    pbr_mat = _make_pbr_mat("CardPBR")
    mesh.materials.append(pbr_mat)
    sc.collection.objects.link(obj)

    nrm_mat = _normal_override_mat()
    dat_mat = _data_override_mat()

    with tempfile.TemporaryDirectory() as td:
        # 1. Albedo + Alpha
        sc.view_layer.material_override = None
        albedo = _render_scene_rgba(sc, os.path.join(td, "albedo.png"))

        # 2. Tangent-Space Normal
        sc.cycles.samples = 4
        sc.view_layer.material_override = nrm_mat
        normal = _render_scene_rgba(sc, os.path.join(td, "normal.png"))

        # 3. Height / Translucency / Micro-AO
        sc.cycles.samples = 12
        sc.view_layer.material_override = dat_mat
        data = _render_scene_rgba(sc, os.path.join(td, "data.png"))

    # Cleanup isolated bake scene.
    bpy.data.scenes.remove(sc)
    for mat in (pbr_mat, nrm_mat, dat_mat):
        bpy.data.materials.remove(mat)
    bpy.data.meshes.remove(mesh)
    if prev and bpy.context.window:
        bpy.context.window.scene = prev

    alpha = np.clip(albedo[..., 3], 0.0, 1.0)
    # Dilate RGB edges so alpha-tested mipmaps stay clean and bright.
    albedo = _dilate_rgba(albedo, alpha, passes=12)
    albedo[..., 3] = alpha

    normal = _dilate_rgba(normal, alpha, passes=10)
    normal[..., 3] = 1.0
    # Neutral tangent normal where completely empty after dilation.
    empty = alpha < 0.01
    normal[empty, 0] = 0.5
    normal[empty, 1] = 0.5
    normal[empty, 2] = 1.0

    # Build pillowy snow-accumulation mask (AS5 v2) in mask.R:
    # Thick, rounded snow pillow over the upper branch spine (v ~ 0.5) modulated by baked 3D height
    # and blurred organically so snow rests like soft pillows while needle tips poke out cleanly.
    h, w = alpha.shape
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xs / max(1, w - 1)
    v = 1.0 - ys / max(1, h - 1)
    height_3d = np.clip(data[..., 0], 0.0, 1.0)
    translucency = np.clip(data[..., 1], 0.0, 1.0)
    micro_ao = np.clip(data[..., 2], 0.25, 1.0)

    if is_conifer:
        spine = np.clip(1.0 - np.abs(v - 0.5) * 2.45, 0.0, 1.0) ** 1.25
        taper = np.clip(1.12 - 0.55 * u, 0.15, 1.0)
        raw_pillow = alpha * spine * taper * (0.55 + 0.65 * height_3d)
        snow_pillow = np.clip(_box_blur(raw_pillow, radius=max(3, size // 64), passes=3) * 1.45, 0.0, 1.0)
    else:
        snow_pillow = np.clip(_box_blur(alpha * height_3d * 0.6, radius=max(2, size // 96), passes=2), 0.0, 1.0)

    mask = np.zeros((h, w, 4), np.float32)
    mask[..., 0] = snow_pillow
    mask[..., 1] = translucency
    mask[..., 2] = micro_ao
    mask[..., 3] = 1.0
    mask = _dilate_rgba(mask, alpha, passes=8)
    mask[..., 3] = 1.0
    return albedo, normal, mask


def bake_conifer_card(style, colours, seed, size=512, cluster=False, sheen=None):
    """Bake 3D conifer spray (cluster=False) or full branch cluster (cluster=True) -> (albedo, normal, mask)."""
    mesh = _build_conifer_mesh(style, colours, seed, cluster=cluster, sheen=sheen)
    return _bake_card_maps(mesh, size, samples=20, is_conifer=True)


def bake_leaf_card(shape, colours, seed, size=512, twig="#5A4A3A"):
    """Bake 3D deciduous leaf sprig -> (albedo, normal, mask)."""
    mesh = _build_leaf_sprig_mesh(shape, colours, seed, twig)
    return _bake_card_maps(mesh, size, samples=20, is_conifer=False)


def bark_t3(style, colour_hex, seed, size=512):
    """Organic layered tileable T3 bark albedo + tangent normal (replaces high-contrast stripe look)."""
    rng = np.random.default_rng(seed + 77)
    base = _hex_srgb(colour_hex)
    # Periodic multi-octave ridge + plate heightfield (strictly seamless on [0, 2pi)).
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32) / size
    u = xs * 2.0 * math.pi
    v = ys * 2.0 * math.pi

    def fbm_periodic(freqs_x, freqs_y, amps, warp_u=0.0):
        out = np.zeros((size, size), np.float32)
        for fx, fy, a in zip(freqs_x, freqs_y, amps):
            ph = rng.uniform(0, 2 * math.pi)
            ph2 = rng.uniform(0, 2 * math.pi)
            out += a * np.sin(fx * (u + warp_u) + fy * v + ph) * np.cos(fy * v * 0.5 + ph2)
        return out

    # Domain warp breaks vertical regularity so bark reads as natural interlocking plates/ridges.
    warp = 0.22 * fbm_periodic([2, 4, 7], [1, 2, 3], [0.55, 0.30, 0.15])
    if style in ("birch", "yellowbirch", "aspen"):
        # Smooth papery bark with subtle horizontal lenticels and soft peeling bands.
        h = 0.55 + 0.14 * fbm_periodic([1, 2, 4], [4, 9, 18], [0.5, 0.3, 0.2], warp * 0.35)
        lenticels = np.clip(fbm_periodic([3, 6], [28, 52], [0.6, 0.4], warp * 0.15), 0.0, 1.0) ** 3.2
        h -= 0.26 * lenticels
        strength = 1.8
    elif style in ("scaly", "fir", "douglas", "pine", "furrowed", "oak"):
        # Interlocking organic plates and warm bark furrows (not sharp vertical zebra stripes).
        plates = np.abs(fbm_periodic([5, 9, 15, 23], [2, 4, 7, 12], [0.42, 0.28, 0.18, 0.12], warp))
        cracks = np.clip(1.0 - plates * 1.45, 0.0, 1.0) ** 1.6
        grain = 0.08 * fbm_periodic([18, 34], [6, 14], [0.6, 0.4], warp * 0.5)
        h = np.clip(0.74 - 0.52 * cracks + grain, 0.0, 1.0)
        strength = 3.2 if style in ("douglas", "furrowed", "oak") else 2.4
    else:
        plates = np.abs(fbm_periodic([6, 11, 19], [3, 6, 10], [0.45, 0.35, 0.20], warp))
        h = np.clip(0.70 - 0.40 * (1.0 - plates) + 0.06 * fbm_periodic([20], [10], [1.0]), 0.0, 1.0)
        strength = 2.2

    h = np.clip(h, 0.0, 1.0)
    # Warm T3 bark colour variation: sunlit ridge warmth vs. deep rich umber crevices (AS3 v2).
    warm_hi = np.clip(base * np.array([1.18, 1.13, 1.06], np.float32), 0.0, 1.0)
    crevice = np.clip(base * np.array([0.48, 0.44, 0.40], np.float32), 0.0, 1.0)
    albedo = np.ones((size, size, 4), np.float32)
    albedo[..., :3] = crevice[None, None, :] + (warm_hi - crevice)[None, None, :] * (h[..., None] ** 0.85)

    # Periodic central-difference tangent normal map.
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * (size * 0.015 * strength)
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * (size * 0.015 * strength)
    nx, ny, nz = -dx, dy, np.ones_like(dx)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    normal = np.ones((size, size, 4), np.float32)
    normal[..., 0] = nx * inv * 0.5 + 0.5
    normal[..., 1] = ny * inv * 0.5 + 0.5
    normal[..., 2] = nz * inv * 0.5 + 0.5
    return albedo, normal
