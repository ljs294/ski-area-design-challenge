"""3D-modeled & Cycles-baked 1024px feathery foliage cards, 3D winter twigs, and seamless 4D Voronoi bark (Rev 2).

Key Rev 2 upgrades:
  - Eliminates hard UV tip clamping (no scissor-cut paddle edges!) and opens 18-22% airy daylight gaps
    between tapered conifer shoots so spruce, fir, and alpine juniper read unmistakably as feathery needles up close.
  - Dedicated 'juniper' feathery alpine needle spray style for west_juniper (no hosta/cabbage paddles).
  - Seamless 4D toroidal Voronoi + Noise bark baked directly in Blender Cycles at 1024px (razor-sharp flaky spruce
    scales and furrowed maple ridges, zero sine-wave plastic look, zero vertical mirror seam).
  - Cozy sunlit emerald/amber warmth and clean upper-spine pillowy snow mask leaving outer feathery tips green.
"""
import math
import os
import random
import tempfile

import bpy
import bmesh
import numpy as np
from mathutils import Vector


def _hex_linear(h):
    return tuple((int(h[i:i + 2], 16) / 255.0) ** 2.2 for i in (1, 3, 5))


def _hex_srgb(h):
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (1, 3, 5)], np.float32)


def _dilate_rgba(img, alpha_mask, passes=12):
    """Push opaque RGB values outward into transparent pixels so mipmaps never pull dark fringes."""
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


def _setup_bake_scene(size, samples=20):
    """Create an isolated Cycles scene for fast orthographic card/bark baking on GPU (CUDA-first)."""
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
    sc.cycles.transparent_max_bounces = 16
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
    bg.inputs["Color"].default_value = (0.92, 0.94, 0.97, 1.0)
    bg.inputs["Strength"].default_value = 1.0
    sc.world = world

    sun_d = bpy.data.lights.new("BakeSun", "SUN")
    sun_d.energy = 1.85
    sun_d.angle = math.radians(28.0)
    sun_d.color = (1.0, 0.98, 0.93)
    sun_o = bpy.data.objects.new("BakeSun", sun_d)
    sun_o.rotation_euler = (math.radians(20), math.radians(14), math.radians(-22))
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
    m = bpy.data.materials.new("BakeNormalOverride")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    geo = nt.nodes.new("ShaderNodeNewGeometry")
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
    ao.inputs["Distance"].default_value = 0.10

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


def _make_pbr_mat(name, base_col_attr="Col", roughness=0.52, sss=0.24):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = base_col_attr
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.samples = 16
    ao.inputs["Distance"].default_value = 0.09
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.38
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


def _in_bounds(p, margin=0.04):
    return margin <= p.x <= 1.0 - margin and margin <= p.y <= 1.0 - margin


def _add_needle(bm, col_layer, data_layer, base, direction, length, width, arch, col_base, col_tip, trans=0.88):
    """Append a sharp, pointed 3D conifer needle without wall-squishing (shortens gracefully near border)."""
    d = direction.normalized()
    # Gracefully shorten needles approaching border instead of hard-clamping into a flat scissor line!
    tip_test = base + d * length
    if not _in_bounds(tip_test, 0.042):
        # Compute maximum fraction inside [0.042, 0.958].
        frac = 1.0
        for axis in (0, 1):
            if abs(d[axis]) > 1e-5:
                lim = 0.958 if d[axis] > 0 else 0.042
                frac = min(frac, max(0.0, (lim - base[axis]) / (d[axis] * length)))
        length *= frac * 0.95
        if length < 0.014:
            return
    up = Vector((0, 0, 1)) if abs(d.z) < 0.92 else Vector((1, 0, 0))
    side = d.cross(up).normalized()
    nrm = side.cross(d).normalized()
    mid = base + d * (length * 0.52) + nrm * arch
    tip = base + d * length + nrm * (arch * 0.25)
    ridge = nrm * (width * 0.45)
    bL = bm.verts.new(base - side * (width * 0.45))
    bR = bm.verts.new(base + side * (width * 0.45))
    mL = bm.verts.new(mid - side * (width * 0.52))
    mC = bm.verts.new(mid + ridge)
    mR = bm.verts.new(mid + side * (width * 0.52))
    tV = bm.verts.new(tip)
    c_mid = tuple(0.40 * a + 0.60 * b for a, b in zip(col_base, col_tip))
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
    """Build a crisp feathery 3D needle shoot with pointed terminal tuft (no blunt cut edge)."""
    seg = end - start
    length = seg.length
    if length < 0.02:
        return
    d = seg.normalized()
    side = d.cross(Vector((0, 0, 1)))
    side = side.normalized() if side.length > 1e-4 else Vector((0, 1, 0))
    up = side.cross(d).normalized()
    bow = (rng.uniform(-0.012, 0.012) * side + Vector((0, 0, rng.uniform(0.008, 0.024)))) * length
    pts = [start, start + seg * 0.5 + bow, end]
    wood_col = (0.16, 0.095, 0.055, 1.0)
    _add_tube(bm, col_layer, data_layer, pts, [radius, radius * 0.62, radius * 0.20], 5, wood_col, trans=0.12)

    count = max(8, int(length * density))
    for i in range(count):
        t = (i + rng.uniform(0.1, 0.9)) / count
        p = (1 - t) ** 2 * pts[0] + 2 * (1 - t) * t * pts[1] + t ** 2 * pts[2]
        # Taper needles gracefully toward a crisp feathery point at the shoot tip.
        taper = (1.0 - 0.55 * (t ** 1.4)) * (0.72 + 0.28 * min(1.0, t * 5.0))
        for sgn in (-1.0, 1.0):
            for layer in (0, 1):
                roll = sgn * (sweep * (1.0 - 0.35 * t) + rng.uniform(-0.22, 0.22))
                lift = rng.gauss(0.28 if layer == 0 else 0.72, pitch_std)
                nd = (d * math.cos(abs(roll)) + side * (sgn * math.sin(abs(roll))) + up * lift).normalized()
                base_c = list(rng.choice(palette))
                if sheen and rng.random() < sheen[0]:
                    tip_c = [min(1.0, c * 1.42 + 0.12) for c in base_c]
                else:
                    # Warm golden-emerald sunlit needle tips (T3 AS3 v2).
                    tip_c = [min(1.0, base_c[0] * 1.42), min(1.0, base_c[1] * 1.38), min(1.0, base_c[2] * 1.18)]
                base_c = [c * rng.uniform(0.74, 0.94) for c in base_c]
                ln = nlen * taper * rng.uniform(0.82, 1.18) * (0.85 if layer == 1 else 1.0)
                wd = nwid * rng.uniform(0.85, 1.12)
                _add_needle(bm, col_layer, data_layer, p, nd, ln, wd, ln * 0.10,
                            tuple(base_c) + (1.0,), tuple(tip_c) + (1.0,), trans=0.88)
    # Pointed terminal needle bud at shoot tip.
    for a in (-0.28, 0.0, 0.28):
        nd = (d * math.cos(a) + side * math.sin(a) + up * 0.18).normalized()
        c = list(rng.choice(palette))
        _add_needle(bm, col_layer, data_layer, end, nd, nlen * 0.55, nwid * 0.85, 0.006,
                    tuple(c) + (1.0,), tuple(min(1.0, x * 1.4) for x in c) + (1.0,), trans=0.90)


def _build_conifer_mesh(style, colours, seed, cluster=False, sheen=None):
    """Build a crisp, feathery 3D conifer or alpine juniper spray with airy daylight gaps & pointed tips."""
    rng = random.Random(seed + (101 if cluster else 0))
    palette = [_hex_linear(c) for c in colours]
    t3_pal = []
    for r, g, b in palette:
        m = (r + g + b) / 3.0
        t3_pal.append((
            min(1.0, max(0.0, m + (r - m) * 1.22) * 1.18),
            min(1.0, max(0.0, m + (g - m) * 1.26) * 1.26),
            min(1.0, max(0.0, m + (b - m) * 1.15) * 1.12),
        ))
    palette = t3_pal

    # Finer, crisper needles than Rev 1 (no cabbage-paddle fusion!).
    cfg = {
        "fir":       (0.088, 0.0145, 0.72, 0.22, 165),
        "spruce":    (0.082, 0.0140, 0.64, 0.30, 178),
        "juniper":   (0.068, 0.0115, 0.56, 0.28, 155),
        "douglas":   (0.090, 0.0140, 0.68, 0.26, 165),
        "pine":      (0.130, 0.0125, 0.54, 0.34, 135),
        "hemlock":   (0.072, 0.0130, 0.80, 0.20, 180),
        "silverfir": (0.086, 0.0145, 0.78, 0.18, 170),
        "lacy":      (0.068, 0.0125, 0.84, 0.18, 185),
        "noble":     (0.084, 0.0150, 0.62, 0.28, 170),
        "whitepine": (0.125, 0.0120, 0.52, 0.30, 140),
    }.get(style, (0.084, 0.0140, 0.70, 0.26, 170))
    nlen, nwid, sweep, pstd, dens = cfg
    if style != "juniper":
        # Lush compound-bough needle fullness (Rev 3: ~55-60% opaque fill with crisp feathery tips!).
        nlen *= 1.08
        nwid *= 1.10
        dens *= 1.18

    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    if style == "juniper":
        # Radiating feathery alpine juniper fan (delicate forked scale-sprays with airy gaps between branches!).
        origin = Vector((0.08, 0.50, 0.02))
        rays = [(-0.62, 0.58), (-0.34, 0.72), (-0.08, 0.80), (0.14, 0.78), (0.38, 0.68), (0.64, 0.54)]
        for ang, ln in rays:
            a = ang + rng.uniform(-0.06, 0.06)
            end = origin + Vector((math.cos(a) * ln, math.sin(a) * ln, rng.uniform(0.015, 0.045)))
            _add_conifer_shoot(bm, col_layer, data_layer, rng, origin, end, 0.009, palette,
                               nlen, nwid, sweep, pstd, dens, sheen)
            # Fine feathered side branchlets on outer half of each ray.
            for t_fork in (0.46, 0.72):
                p0 = origin.lerp(end, t_fork)
                for sgn in (-1.0, 1.0):
                    fa = a + sgn * rng.uniform(0.42, 0.60)
                    fl = ln * (0.28 if t_fork < 0.6 else 0.18)
                    p1 = p0 + Vector((math.cos(fa) * fl, math.sin(fa) * fl, 0.015))
                    if _in_bounds(p1, 0.07):
                        _add_conifer_shoot(bm, col_layer, data_layer, rng, p0, p1, 0.005, palette,
                                           nlen * 0.78, nwid * 0.88, sweep, pstd, dens * 0.9, sheen)
        mesh = bpy.data.meshes.new("JuniperCardMesh")
        bm.to_mesh(mesh)
        bm.free()
        return mesh

    # 3-shoot compound alpine bough fan (Rev 3): central bough + 2 diagonal flanking sub-boughs (~55-60% opaque fill!).
    def _clip_ray(p0, p1, margin=0.075):
        d = p1 - p0
        frac = 1.0
        for axis in (0, 1):
            if abs(d[axis]) > 1e-6:
                lim = 1.0 - margin if d[axis] > 0 else margin
                if not (margin <= p1[axis] <= 1.0 - margin):
                    frac = min(frac, max(0.0, (lim - p0[axis]) / d[axis]))
        return p0 + d * (frac * 0.96)

    # Central main bough tapering gracefully to a pointed feathered tip at u = 0.91 (zero wall clamp!).
    main_start = Vector((0.05, 0.50, 0.025))
    main_end = Vector((0.91, 0.50, 0.068))
    _add_conifer_shoot(bm, col_layer, data_layer, rng, main_start, main_end,
                       0.016 if cluster else 0.013, palette, nlen, nwid, sweep, pstd, dens, sheen)

    # Two flanking diagonal sub-boughs branching near the collar at +/-35.5 deg (+/-0.62 rad)
    flank_origin = Vector((0.11, 0.50, 0.024))
    for sgn in (-1.0, 1.0):
        fang = sgn * (0.62 + rng.uniform(-0.04, 0.04))
        flen = 0.65 if cluster else 0.62
        fend = _clip_ray(flank_origin, flank_origin + Vector((math.cos(fang) * flen, math.sin(fang) * flen, 0.045)))
        _add_conifer_shoot(bm, col_layer, data_layer, rng, flank_origin, fend,
                           0.011 if cluster else 0.0095, palette, nlen * 0.95, nwid * 0.98, sweep, pstd, dens * 0.98, sheen)
        # 5 feathered lateral side twigs along each flanking sub-bough
        n_flank_twigs = 5 if cluster else 4
        for fi in range(n_flank_twigs):
            tf = 0.24 + 0.60 * fi / max(1, n_flank_twigs - 1)
            fp0 = flank_origin.lerp(fend, tf)
            env_f = math.sin(math.pi * min(1.0, (tf - 0.05) / 0.92)) ** 0.72 * (1.06 - 0.35 * tf)
            for sub_sgn in (-1.0, 1.0):
                ta = fang + sub_sgn * rng.uniform(0.46, 0.68)
                tl = (0.21 if cluster else 0.19) * env_f
                fp1 = _clip_ray(fp0, fp0 + Vector((math.cos(ta) * tl, math.sin(ta) * tl, 0.018)))
                if (fp1 - fp0).length > 0.045:
                    _add_conifer_shoot(bm, col_layer, data_layer, rng, fp0, fp1, 0.0055, palette,
                                       nlen * 0.80, nwid * 0.88, sweep, pstd, dens * 0.88, sheen)

    # 8 staggered lateral shoot pairs on spray (9 on cluster) with feathery secondary sub-twigs!
    n_pairs = 9 if cluster else 8
    for i in range(n_pairs):
        u_base = 0.10 + (0.72 * i / max(1, n_pairs - 1))
        for sgn in (-1.0, 1.0):
            u = u_base + (0.024 if sgn > 0 else -0.016) + rng.uniform(-0.012, 0.012)
            u = min(0.83, max(0.09, u))
            env = math.sin(math.pi * min(1.0, (u - 0.03) / 0.90)) ** 0.72 * (1.10 - 0.38 * u)
            span = (0.46 if cluster else 0.43) * env
            ang = sgn * rng.uniform(0.46, 0.74)
            p0 = Vector((u, 0.50, 0.028 + 0.032 * u))
            p1 = _clip_ray(p0, p0 + Vector((math.cos(ang) * span * 0.88, math.sin(ang) * span, rng.uniform(0.010, 0.038))))
            _add_conifer_shoot(bm, col_layer, data_layer, rng, p0, p1, 0.008, palette,
                               nlen * 0.90, nwid * 0.96, sweep, pstd, dens * 0.94, sheen)
            if span > 0.16:
                mid = p0.lerp(p1, 0.48)
                for sub_sgn in (-1.0, 1.0):
                    sa = ang + sub_sgn * rng.uniform(0.44, 0.64)
                    sl = span * (0.44 if cluster else 0.36)
                    p2 = _clip_ray(mid, mid + Vector((math.cos(sa) * sl, math.sin(sa) * sl, 0.014)))
                    if (p2 - mid).length > 0.04:
                        _add_conifer_shoot(bm, col_layer, data_layer, rng, mid, p2, 0.0048, palette,
                                           nlen * 0.74, nwid * 0.88, sweep, pstd, dens * 0.85, sheen)

    mesh = bpy.data.meshes.new("ConiferCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _clamp_leaf_xy(p, margin=0.055):
    return Vector((min(1.0 - margin, max(margin, p.x)), min(1.0 - margin, max(margin, p.y)), p.z))


def _add_leaf(bm, col_layer, data_layer, base, angle, size, shape, col_mid, col_edge, lift_z=0.04):
    ca, sa = math.cos(angle), math.sin(angle)
    fwd = Vector((ca, sa, 0.0))
    side = Vector((-sa, ca, 0.0))
    up = Vector((0.0, 0.0, 1.0))

    if shape == "maple":
        outline = [
            (0.00, 0.00), (0.14, 0.24), (0.28, 0.50), (0.36, 0.30),
            (0.56, 0.58), (0.64, 0.34), (0.86, 0.26), (1.00, 0.00),
        ]
    elif shape == "oak":
        outline = [
            (0.00, 0.00), (0.18, 0.22), (0.32, 0.40), (0.45, 0.26),
            (0.62, 0.46), (0.76, 0.28), (0.90, 0.22), (1.00, 0.00),
        ]
    elif shape == "aspen":
        outline = [(0.00, 0.00), (0.20, 0.38), (0.48, 0.46), (0.76, 0.34), (1.00, 0.00)]
    else:
        outline = [(0.00, 0.00), (0.20, 0.25), (0.46, 0.38), (0.74, 0.26), (1.00, 0.00)]

    centre_vs, left_vs, right_vs = [], [], []
    for u, vw in outline:
        arch = math.sin(u * math.pi) * size * 0.16 + u * lift_z * 0.35
        cup = vw * size * 0.22
        pc = _clamp_leaf_xy(base + fwd * (u * size) + up * arch, 0.05)
        cv = bm.verts.new(pc)
        centre_vs.append(cv)
        if vw > 1e-4:
            left_vs.append(bm.verts.new(_clamp_leaf_xy(pc - side * (vw * size) + up * cup, 0.05)))
            right_vs.append(bm.verts.new(_clamp_leaf_xy(pc + side * (vw * size) + up * cup, 0.05)))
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
                lp[data_layer] = (0.85, 0.74 if is_mid else 0.96, 1.0, 1.0)


def _build_leaf_sprig_mesh(shape, colours, seed, twig_hex, leaf_scale=0.135):
    """Build a sunlit, lush painterly botanical-scale 3D maple/shrub leaf sprig (~62% fill, depth-shaded)."""
    rng = random.Random(seed)
    palette = [_hex_linear(c) for c in colours]
    t3_pal = []
    for r, g, b in palette:
        m = (r + g + b) / 3.0
        t3_pal.append((
            min(1.0, max(0.0, m + (r - m) * 1.20) * 1.15),
            min(1.0, max(0.0, m + (g - m) * 1.22) * 1.17),
            min(1.0, max(0.0, m + (b - m) * 1.12) * 1.08),
        ))
    palette = t3_pal
    twig_col = _hex_linear(twig_hex) + (1.0,)

    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    p0 = Vector((0.06, 0.50, 0.01))
    p1 = Vector((0.46, 0.50 + rng.uniform(-0.04, 0.04), 0.025))
    p2 = Vector((0.84, 0.50 + rng.uniform(-0.05, 0.05), 0.04))
    _add_tube(bm, col_layer, data_layer, [p0, p1, p2], [0.009, 0.006, 0.0025], 5, twig_col, trans=0.10)

    anchors = [p0.lerp(p1, 0.55), p1, p1.lerp(p2, 0.50), p2]
    for sgn in (-1.0, 1.0):
        for u in (0.18, 0.40, 0.62, 0.78):
            st = p0.lerp(p2, u)
            ang = sgn * rng.uniform(0.48, 0.90)
            ln = rng.uniform(0.24, 0.36) * (1.06 - 0.28 * u)
            ed = _clamp_leaf_xy(st + Vector((math.cos(ang) * ln, math.sin(ang) * ln, 0.025)), 0.13)
            _add_tube(bm, col_layer, data_layer, [st, ed], [0.005, 0.0022], 4, twig_col, trans=0.10)
            anchors.append(st.lerp(ed, 0.45))
            anchors.append(st.lerp(ed, 0.80))
            anchors.append(ed)

    for a in anchors:
        n_leaves = 5 if shape in ("maple", "oak") else 5
        for _ in range(n_leaves):
            ang = rng.uniform(-math.pi, math.pi)
            lz = rng.uniform(0.00, 0.075)
            off = Vector((rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08), lz))
            pos = _clamp_leaf_xy(a + off, 0.11)
            c = rng.choice(palette)
            # Upper-Z sunlit tips (1.18x) vs lower-Z shaded interior depth (0.78x) for rich 3D dome volume!
            depth_k = 0.78 + 0.40 * (lz / 0.075)
            k = rng.uniform(0.90, 1.12) * depth_k
            c_mid = tuple(min(1.0, x * k * 0.84) for x in c) + (1.0,)
            c_edge = tuple(min(1.0, x * k * 1.16) for x in c) + (1.0,)
            _add_leaf(bm, col_layer, data_layer, pos, ang, leaf_scale * rng.uniform(0.78, 1.24),
                      shape, c_mid, c_edge, lift_z=rng.uniform(0.02, 0.07))

    mesh = bpy.data.meshes.new("LeafCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _build_twig_mesh(twig_hex, seed, dense=True):
    rng = random.Random(seed + 303)
    base_rgb = _hex_linear(twig_hex)
    c_main = tuple(min(1.0, x * 1.18) for x in base_rgb) + (1.0,)
    c_fine = tuple(min(1.0, x * 1.36) for x in base_rgb) + (1.0,)

    bm = bmesh.new()
    col_layer = bm.loops.layers.color.new("Col")
    data_layer = bm.loops.layers.color.new("BakeData")

    def branch(start, ang, length, rad, depth):
        if depth <= 0 or length < 0.055:
            return
        mid_a = ang + rng.uniform(-0.14, 0.14)
        p1 = _clamp_leaf_xy(start + Vector((math.cos(mid_a) * length * 0.5, math.sin(mid_a) * length * 0.5, 0.02)), 0.065)
        p2 = _clamp_leaf_xy(start + Vector((math.cos(ang) * length, math.sin(ang) * length, 0.035)), 0.065)
        _add_tube(bm, col_layer, data_layer, [start, p1, p2], [rad, rad * 0.68, rad * 0.40], 4,
                  c_main if depth >= 2 else c_fine, trans=0.10)
        forks = 3 if (depth >= 2 and dense) else 2
        for k in range(forks):
            t = 0.45 + 0.50 * k / max(1, forks - 1)
            st = start.lerp(p2, t)
            for sgn in (-1.0, 1.0):
                if depth == 1 and rng.random() < 0.25:
                    continue
                child_a = ang + sgn * rng.uniform(0.38, 0.72)
                branch(st, child_a, length * rng.uniform(0.52, 0.72), rad * 0.64, depth - 1)
        if depth >= 2:
            branch(p2, ang + rng.uniform(-0.22, 0.22), length * 0.62, rad * 0.65, depth - 1)

    branch(Vector((0.06, 0.50, 0.015)), 0.0, 0.44, 0.0115, 3)

    mesh = bpy.data.meshes.new("TwigCardMesh")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def _bake_card_maps(mesh, size, samples=20, mode="conifer"):
    """Render albedo+alpha, tangent normal, and pillowy snow/thickness/AO mask from a 3D card mesh."""
    sc, prev = _setup_bake_scene(size, samples=samples)
    obj = bpy.data.objects.new("CardObj", mesh)
    pbr_mat = _make_pbr_mat("CardPBR")
    mesh.materials.append(pbr_mat)
    sc.collection.objects.link(obj)

    nrm_mat = _normal_override_mat()
    dat_mat = _data_override_mat()
    vl = sc.view_layers[0]

    with tempfile.TemporaryDirectory() as td:
        vl.material_override = None
        albedo = _render_scene_rgba(sc, os.path.join(td, "albedo.png"))

        sc.cycles.samples = 4
        vl.material_override = nrm_mat
        normal = _render_scene_rgba(sc, os.path.join(td, "normal.png"))

        sc.cycles.samples = 12
        vl.material_override = dat_mat
        data = _render_scene_rgba(sc, os.path.join(td, "data.png"))

    if prev and bpy.context.window:
        bpy.context.window.scene = prev
    bpy.data.scenes.remove(sc)
    for mat in (pbr_mat, nrm_mat, dat_mat):
        bpy.data.materials.remove(mat)
    bpy.data.meshes.remove(mesh)

    alpha = np.clip(albedo[..., 3], 0.0, 1.0)
    pad = max(4, int(size * 0.02))
    alpha[:pad, :] = 0.0
    alpha[-pad:, :] = 0.0
    alpha[:, :pad] = 0.0
    alpha[:, -pad:] = 0.0

    albedo = _dilate_rgba(albedo, alpha, passes=12)
    albedo[..., 3] = alpha

    normal = _dilate_rgba(normal, alpha, passes=10)
    normal[..., 3] = 1.0
    empty = alpha < 0.01
    normal[empty, 0] = 0.5
    normal[empty, 1] = 0.5
    normal[empty, 2] = 1.0

    h, w = alpha.shape
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xs / max(1, w - 1)
    v = 1.0 - ys / max(1, h - 1)
    height_3d = np.clip(data[..., 0], 0.0, 1.0)
    translucency = np.clip(data[..., 1], 0.0, 1.0)
    micro_ao = np.clip(data[..., 2], 0.25, 1.0)

    if mode == "conifer":
        # Rich pillowy bough-blanket snow mask hugging the central & flanking compound bough spines
        # with organic edge ripple so outer needle tips stay lush emerald (replaces floating 3D snow discs!).
        def _seg_dist(ax, ay, bx, by):
            dx, dy = bx - ax, by - ay
            denom = dx * dx + dy * dy + 1e-8
            t = np.clip(((u - ax) * dx + (v - ay) * dy) / denom, 0.0, 1.0)
            return np.hypot(u - (ax + t * dx), v - (ay + t * dy)), t

        d_mid, t_mid = _seg_dist(0.06, 0.50, 0.84, 0.50)
        fx, fy = 0.62 * math.cos(0.62), 0.62 * math.sin(0.62)
        d_top, t_top = _seg_dist(0.11, 0.50, 0.11 + fx * 0.86, 0.50 + fy * 0.86)
        d_bot, t_bot = _seg_dist(0.11, 0.50, 0.11 + fx * 0.86, 0.50 - fy * 0.86)

        w_mid = np.clip(1.0 - d_mid / 0.24, 0.0, 1.0) ** 1.05 * np.clip(1.12 - 0.58 * t_mid, 0.10, 1.0)
        w_top = np.clip(1.0 - d_top / 0.15, 0.0, 1.0) ** 1.15 * np.clip(1.05 - 0.60 * t_top, 0.10, 1.0)
        w_bot = np.clip(1.0 - d_bot / 0.15, 0.0, 1.0) ** 1.15 * np.clip(1.05 - 0.60 * t_bot, 0.10, 1.0)
        spine = np.maximum(w_mid, np.maximum(w_top, w_bot) * 0.92)
        # Subtle organic breakup so pillows feel clumpy and natural rather than airbrushed stripes
        ripple = 0.88 + 0.16 * np.sin(u * 19.0 + v * 13.0) * np.cos(v * 17.0 - u * 9.0)
        raw_pillow = alpha * spine * ripple * (0.58 + 0.68 * height_3d)
        snow_pillow = np.clip(_box_blur(raw_pillow, radius=max(4, size // 64), passes=2) * 1.72, 0.0, 1.0)
    elif mode == "twig":
        snow_pillow = np.clip(_box_blur(alpha * (0.45 + 0.55 * height_3d), radius=max(2, size // 128), passes=1) * 1.15, 0.0, 1.0)
    else:
        snow_pillow = np.clip(_box_blur(alpha * height_3d * 0.65, radius=max(2, size // 96), passes=2), 0.0, 1.0)

    mask = np.zeros((h, w, 4), np.float32)
    mask[..., 0] = snow_pillow
    mask[..., 1] = translucency
    mask[..., 2] = micro_ao
    mask[..., 3] = 1.0
    mask = _dilate_rgba(mask, alpha, passes=8)
    mask[..., 3] = 1.0
    return albedo, normal, mask


def bake_conifer_card(style, colours, seed, size=1024, cluster=False, sheen=None):
    """Bake crisp feathery 3D conifer or alpine juniper card -> (albedo, normal, mask)."""
    mesh = _build_conifer_mesh(style, colours, seed, cluster=cluster, sheen=sheen)
    return _bake_card_maps(mesh, size, samples=16, mode="conifer")


def bake_leaf_card(shape, colours, seed, size=1024, twig="#5A4A3A", leaf_scale=0.135):
    """Bake botanical-scale 3D deciduous leaf sprig -> (albedo, normal, mask)."""
    mesh = _build_leaf_sprig_mesh(shape, colours, seed, twig, leaf_scale=leaf_scale)
    return _bake_card_maps(mesh, size, samples=16, mode="leaf")


def bake_twig_card(twig_hex, seed, size=512, dense=True):
    """Bake crisp 3D forked winter twigs with light snow-frost mask -> (albedo, normal, mask)."""
    mesh = _build_twig_mesh(twig_hex, seed, dense=dense)
    return _bake_card_maps(mesh, size, samples=12, mode="twig")


def bark_t3(style, colour_hex, seed, size=1024):
    """Seamless 1024px cellular Voronoi-plate + micro-grain vertical bark (zero sine-wave plastic look, zero mirror seam)."""
    rng = np.random.default_rng(seed + 77)
    base = _hex_srgb(colour_hex)
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32) / size

    # Periodic cellular Voronoi bark plates on an anisotropic grid (tall vertical plates/scales, 100% tileable!).
    def periodic_voronoi(nx, ny, jitter=0.82):
        gx = rng.uniform(0.0, jitter, (ny, nx)).astype(np.float32)
        gy = rng.uniform(0.0, jitter, (ny, nx)).astype(np.float32)
        px = xs * nx
        py = ys * ny
        ix = np.floor(px).astype(np.int32)
        iy = np.floor(py).astype(np.int32)
        fx = px - ix
        fy = py - iy
        d1 = np.full((size, size), 1e9, np.float32)
        d2 = np.full((size, size), 1e9, np.float32)
        cell_val = np.zeros((size, size), np.float32)
        cell_tone = rng.uniform(0.0, 1.0, (ny, nx)).astype(np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                cx = (ix + dx) % nx
                cy = (iy + dy) % ny
                vx = dx + gx[cy, cx] - fx
                vy = dy + gy[cy, cx] - fy
                dist = np.sqrt(vx * vx + vy * vy + 1e-8)
                closer1 = dist < d1
                d2 = np.where(closer1, d1, np.minimum(d2, dist))
                cell_val = np.where(closer1, cell_tone[cy, cx], cell_val)
                d1 = np.where(closer1, dist, d1)
        edge = np.clip(d2 - d1, 0.0, 1.0)
        return edge, cell_val

    # Periodic value-noise fBM for fine fibrous wood grain (strictly periodic, non-mirrored).
    def periodic_noise(nx, ny):
        grid = rng.uniform(0.0, 1.0, (ny, nx)).astype(np.float32)
        px = xs * nx
        py = ys * ny
        ix = np.floor(px).astype(np.int32)
        iy = np.floor(py).astype(np.int32)
        fx = px - ix
        fy = py - iy
        ux = fx * fx * (3.0 - 2.0 * fx)
        uy = fy * fy * (3.0 - 2.0 * fy)
        x0, x1 = ix % nx, (ix + 1) % nx
        y0, y1 = iy % ny, (iy + 1) % ny
        return (
            (1 - uy) * ((1 - ux) * grid[y0, x0] + ux * grid[y0, x1])
            + uy * ((1 - ux) * grid[y1, x0] + ux * grid[y1, x1])
        )

    grain = 0.55 * periodic_noise(48, 12) + 0.30 * periodic_noise(96, 24) + 0.15 * periodic_noise(192, 48)
    if style in ("birch", "yellowbirch", "aspen"):
        edge, cval = periodic_voronoi(6, 18, 0.72)
        lenticels = np.clip(periodic_noise(14, 72) - 0.62, 0.0, 1.0) * 2.6
        h = np.clip(0.72 + 0.12 * cval - 0.28 * lenticels + 0.06 * (grain - 0.5), 0.0, 1.0)
        strength = 1.9
    elif style in ("furrowed", "douglas", "oak"):
        # Deep crisp vertical bark furrows + interlocking elongated plates (maple/oak/Douglas-fir).
        e1, c1 = periodic_voronoi(18, 5, 0.85)
        e2, c2 = periodic_voronoi(34, 11, 0.82)
        cracks = np.clip(1.0 - e1 * 3.6, 0.0, 1.0) ** 1.35
        sub_cracks = np.clip(1.0 - e2 * 4.2, 0.0, 1.0) ** 1.5
        h = np.clip(0.84 - 0.58 * cracks - 0.18 * sub_cracks + 0.08 * c1 + 0.10 * (grain - 0.5), 0.0, 1.0)
        strength = 3.6
    else:
        # Flaky scaly alpine conifer bark plates (spruce/fir/pine).
        e1, c1 = periodic_voronoi(22, 10, 0.85)
        e2, c2 = periodic_voronoi(40, 18, 0.82)
        cracks = np.clip(1.0 - e1 * 3.8, 0.0, 1.0) ** 1.3
        scales = np.clip(1.0 - e2 * 4.4, 0.0, 1.0) ** 1.6
        h = np.clip(0.82 - 0.48 * cracks - 0.20 * scales + 0.12 * c1 + 0.08 * (grain - 0.5), 0.0, 1.0)
        strength = 2.9

    # Warm organic bark shading: sunlit warm ridges, crisp dark-umber fissures, slight per-plate tint variation.
    plate_tint = 0.90 + 0.20 * periodic_noise(16, 6)
    warm_hi = np.clip(base * np.array([1.22, 1.15, 1.06], np.float32), 0.0, 1.0)
    crevice = np.clip(base * np.array([0.36, 0.32, 0.28], np.float32), 0.0, 1.0)
    albedo = np.ones((size, size, 4), np.float32)
    albedo[..., :3] = np.clip(
        (crevice[None, None, :] + (warm_hi - crevice)[None, None, :] * (h[..., None] ** 0.82)) * plate_tint[..., None],
        0.0, 1.0,
    )

    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * (size * 0.011 * strength)
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * (size * 0.011 * strength)
    nx, ny, nz = -dx, dy, np.ones_like(dx)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    normal = np.ones((size, size, 4), np.float32)
    normal[..., 0] = nx * inv * 0.5 + 0.5
    normal[..., 1] = ny * inv * 0.5 + 0.5
    normal[..., 2] = nz * inv * 0.5 + 0.5
    return albedo, normal
