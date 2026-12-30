"""Gate 1 Rev 3 verification renderer: Lush Style A+ trees/shrubs + canonical G3 3D ribbon grass + Wide Resort Panorama.

    blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/render_rev3_verify.py -- \
        --trees DIR --flora DIR --out DIR [--grade bluebird|plain] [--fast 1]

Renders 16 Bluebird-graded Cycles stills + rev3_stats.json:
  Diagnostics & Lineups:
    - rev3-textures.png                  (2x2 1024px: compound spruce, feathery juniper, lush maple, Voronoi bark)
    - rev3-conifers-winter-lineup.png    (Style A+ Spruce & Fir pair + 1.8 m skier)
    - rev3-conifers-winter-closeup.png   (6 m close-up: pillowy bough-blanket snow, zero floating discs, bark)
    - rev3-conifers-summer-closeup.png   (6 m close-up: lush compound emerald boughs & dark inner crown core)
    - rev3-maple-summer.png / rev3-maple-autumn.png / rev3-maple-winter.png
    - rev3-flora-lineup-summer.png / rev3-flora-lineup-winter.png
  18-Degree Sloped Ski Trail:
    - rev3-trail-skier-summer.png / rev3-trail-skier-earlysnow.png (velvety 10-15 cm G3 mowed buried under 22 cm snow!)
    - rev3-trail-tycoon-{summer,autumn,earlysnow,midwinter}.png
  Wide Panoramic Ski Resort Vista (140 m x 160 m, twin runs + center island + ~280 trees + 10 skiers):
    - rev3-panorama-summer.png / rev3-panorama-autumn.png / rev3-panorama-midwinter.png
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
TREES_DIR = os.path.abspath(os.path.join(HERE, "..", "trees"))
sys.path.insert(0, HERE)
sys.path.insert(0, TREES_DIR)

import build_trees as bt          # noqa: E402
import build_flora as bf          # noqa: E402
import render_preview as rp       # noqa: E402
import render_trail_scale as rts  # noqa: E402

GRADE = True


def _tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def _alpha_card_area(obj):
    alpha_idx = set()
    for idx, m in enumerate(obj.data.materials):
        if m is None or not m.use_nodes:
            continue
        has_tex_alpha = any(
            lk.from_socket.name == "Alpha" and lk.from_node.type == "TEX_IMAGE"
            for lk in m.node_tree.links
        )
        if has_tex_alpha:
            alpha_idx.add(idx)
    return round(sum(p.area for p in obj.data.polygons if p.material_index in alpha_idx), 1)


def _opaque_fill_pct(png_path, cutoff=0.4):
    if not os.path.exists(png_path):
        return None
    img = bpy.data.images.load(png_path, check_existing=False)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    alpha = px.reshape(h, w, 4)[..., 3]
    return round(float((alpha > cutoff).mean() * 100.0), 1)


def make_terrain_mat(name, col_a_hex, col_b_hex, is_snow=False):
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
    bsdf.inputs["Roughness"].default_value = 0.44 if is_snow else 0.88
    if is_snow and "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.25
    if is_snow and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.14

    tc = nt.nodes.new("ShaderNodeTexCoord")
    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 0.12 if not is_snow else 0.06
    n_macro.inputs["Detail"].default_value = 5.0
    n_macro.inputs["Roughness"].default_value = 0.62
    link(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_micro = nt.nodes.new("ShaderNodeTexNoise")
    n_micro.inputs["Scale"].default_value = 2.6 if not is_snow else 16.0
    n_micro.inputs["Detail"].default_value = 4.0
    link(tc.outputs["Object"], n_micro.inputs["Vector"])

    mix_n = nt.nodes.new("ShaderNodeMath")
    mix_n.operation = "MULTIPLY_ADD"
    mix_n.inputs[1].default_value = 0.72
    link(n_macro.outputs["Fac"], mix_n.inputs[0])
    m2 = nt.nodes.new("ShaderNodeMath")
    m2.operation = "MULTIPLY"
    m2.inputs[1].default_value = 0.28
    link(n_micro.outputs["Fac"], m2.inputs[0])
    link(m2.outputs["Value"], mix_n.inputs[2])

    ramp = nt.nodes.new("ShaderNodeMapRange")
    ramp.inputs["From Min"].default_value, ramp.inputs["From Max"].default_value = 0.30, 0.72
    ramp.clamp = True
    link(mix_n.outputs["Value"], ramp.inputs["Value"])

    col = nt.nodes.new("ShaderNodeMix")
    col.data_type = "RGBA"
    col.inputs["A"].default_value = rp.srgb(col_a_hex)
    col.inputs["B"].default_value = rp.srgb(col_b_hex)
    link(ramp.outputs["Result"], col.inputs["Factor"])
    link(col.outputs["Result"], bsdf.inputs["Base Color"])

    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.16 if is_snow else 0.28
    bump.inputs["Distance"].default_value = 0.04
    link(n_micro.outputs["Fac"], bump.inputs["Height"])
    link(bump.outputs["Normal"], bsdf.inputs["Normal"])

    link(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return m


def apply_season_state(species, seasons, tree_season, flora_season, ground_hex):
    stage = rp.STAGES[tree_season]
    winter_trees = tree_season == "winter"
    early_snow = flora_season == "early-snow"
    flora_autumn = 1.0 if flora_season == "autumn" else 0.0
    flora_straw = 1.0 if flora_season in ("early-snow", "winter") else 0.0
    flora_snow = 1.0 if flora_season == "winter" else (0.55 if early_snow else 0.0)
    ground_rgba = rp.srgb(ground_hex)

    for m in bpy.data.materials:
        if not m.use_nodes or not m.node_tree:
            continue
        nodes = m.node_tree.nodes
        nm = m.name
        is_flora = any(nm.startswith(p) for p in ("grass_", "west_", "east_", "glade_", "meadow_"))
        if is_flora:
            if "AutumnMix" in nodes:
                nodes["AutumnMix"].outputs[0].default_value = flora_autumn
            if "WinterMix" in nodes:
                nodes["WinterMix"].outputs[0].default_value = flora_straw
            if "SnowLoad" in nodes:
                nodes["SnowLoad"].outputs[0].default_value = flora_snow
            if "GroundTint" in nodes:
                nodes["GroundTint"].outputs[0].default_value = ground_rgba
            if "LeafShow" in nodes:
                is_grass = any(k in nm for k in ("grass_", "fern"))
                if flora_season == "winter":
                    nodes["LeafShow"].outputs[0].default_value = 0.0
                elif early_snow:
                    nodes["LeafShow"].outputs[0].default_value = 1.0 if is_grass else 0.15
                else:
                    nodes["LeafShow"].outputs[0].default_value = 1.0
            continue

        if "SnowLoad" in nodes:
            if nm.endswith("_Bark"):
                sn = 0.60 if winter_trees else (0.25 if early_snow else 0.0)
            elif nm.endswith("_Twigs"):
                sn = 0.55 if winter_trees else (0.25 if early_snow else 0.0)
            elif nm.endswith("_Leaves") or nm.endswith("_LeavesKept"):
                sn = 0.0
            else:
                sn = 1.0 if winter_trees else (0.48 if early_snow else 0.0)
            nodes["SnowLoad"].outputs[0].default_value = sn
        if "LeafShow" in nodes:
            nodes["LeafShow"].outputs[0].default_value = stage["show"]
        if "ColourMix" in nodes:
            nodes["ColourMix"].outputs[0].default_value = stage["colour"]
        if "Tint" in nodes:
            nodes["Tint"].outputs[0].default_value = stage["tint"]

    for sp in species:
        imgs = seasons.get(sp["id"]) or {}
        if not imgs:
            continue
        mat_kept = bpy.data.materials.get(f"{sp['id']}_LeavesKept")
        if mat_kept and mat_kept.use_nodes:
            kept = mat_kept.node_tree.nodes
            img = imgs.get(stage["kept"]) or imgs["autumn"]
            kept["Tex"].image = img
            kept["Tex2"].image = img


def scatter_grid(x0, x1, y0, y1, spacing, rng, jitter=0.38):
    pts = []
    nx = max(1, int(round((x1 - x0) / spacing)))
    ny = max(1, int(round((y1 - y0) / spacing)))
    dx = (x1 - x0) / nx
    dy = (y1 - y0) / ny
    for iy in range(ny):
        for ix in range(nx):
            x = x0 + (ix + 0.5 + rng.uniform(-jitter, jitter)) * dx
            y = y0 + (iy + 0.5 + rng.uniform(-jitter, jitter)) * dy
            pts.append((x, y))
    return pts


def pano_z(x, y):
    """Broad 140m x 160m mountainside with 18-deg pitch and natural glacial bowls/shoulders."""
    return (
        y * rts.SLOPE_TAN
        + 1.6 * math.sin(x * 0.042 + 0.4) * math.cos(y * 0.036)
        + 0.7 * math.sin(x * 0.085 - y * 0.062)
    )


def make_pano_slope(name, x0, x1, y0, y1, z_off, nx, ny, mat, strata_mat=None):
    mesh = bpy.data.meshes.new(name)
    verts, faces = [], []
    for iy in range(ny + 1):
        y = y0 + (y1 - y0) * iy / ny
        for ix in range(nx + 1):
            x = x0 + (x1 - x0) * ix / nx
            verts.append((x, y, pano_z(x, y) + z_off))
    row = nx + 1
    for iy in range(ny):
        for ix in range(nx):
            a = iy * row + ix
            faces.append((a, a + 1, a + row + 1, a + row))
    mats = [0] * len(faces)
    if strata_mat is not None:
        base_z = pano_z(0, y0) - 6.0
        b0 = len(verts)
        for ix in range(nx + 1):
            x = x0 + (x1 - x0) * ix / nx
            verts.append((x, y0, base_z))
        for ix in range(nx):
            faces.append((b0 + ix, b0 + ix + 1, ix + 1, ix))
            mats.append(1)
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(mat)
    if strata_mat is not None:
        mesh.materials.append(strata_mat)
    mesh.polygons.foreach_set("material_index", mats)
    mesh.polygons.foreach_set("use_smooth", [True] * len(faces))
    o = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(o)
    return o


def add_pole_at(x, y, z):
    bpy.ops.mesh.primitive_cylinder_add(radius=0.03, depth=2.2, location=(x, y, z + 1.05))
    p = bpy.context.object
    p.data.materials.append(rp.flat_material("SafetyOrange", rp.srgb("#E86018")))
    return p


def build_assets(trees_dir, flora_dir):
    species_all = json.load(open(os.path.join(TREES_DIR, "species.json"), encoding="utf-8"))["species"]
    pilot_ids = ("engelmann_spruce", "subalpine_fir", "sugar_maple")
    species = [s for s in species_all if s["id"] in pilot_ids]

    flora_all = json.load(open(os.path.join(HERE, "flora.json"), encoding="utf-8"))["models"]
    flora_models = [m for m in flora_all if m.get("pilot")]

    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)

    trees, seasons = {}, {}
    stats = {"trees": {}, "flora": {}, "texturesOpaquePct": {}}
    for sp in species:
        sid = sp["id"]
        near, far, seas = rts._tree_mats_from_disk(sp, trees_dir)
        if near is None:
            near, far, seas = bt.species_materials(sp, trees_dir)
        seasons[sid] = seas
        made_variants = []
        for v in range(3):
            seed = zlib.crc32(f"{sid}:{v}".encode())
            lo, hi = sp["height"]
            h = bt.lerp(lo, hi, random.Random(seed).random())
            spv = dict(sp)
            if "variantWidth" in sp:
                spv["crownRadius"] = sp["crownRadius"] * sp["variantWidth"][v]
            if "variantBase" in sp:
                spv["crownBase"] = sp["crownBase"] * sp["variantBase"][v]
            if isinstance(sp.get("lowLimbs"), list):
                spv["lowLimbs"] = sp["lowLimbs"][v]
            fn = bt.build_conifer if sp["form"] == "conifer" else bt.build_deciduous
            lods = [fn(spv, random.Random(seed), bt.LODS[li], h).to_object(f"{sid}_v{v}_LOD{li}", near if li == 0 else far) for li in range(3)]
            made_variants.append({"variant": v, "height": round(h, 2), "lods": lods})
        trees[sid] = made_variants
        stats["trees"][sid] = [
            {
                "variant": mv["variant"],
                "height": mv["height"],
                "tris": [_tri_count(o) for o in mv["lods"]],
                "alphaCardM2": [_alpha_card_area(o) for o in mv["lods"]],
            }
            for mv in made_variants
        ]

    # Texture opaque fill diagnostics
    for label, p in (
        ("engelmann_spruce_spray", os.path.join(trees_dir, "textures", "engelmann_spruce_spray.png")),
        ("subalpine_fir_spray", os.path.join(trees_dir, "textures", "subalpine_fir_spray.png")),
        ("sugar_maple_leaves_summer", os.path.join(trees_dir, "textures", "sugar_maple_leaves_summer.png")),
        ("west_juniper_summer", os.path.join(flora_dir, "textures", "west_juniper_summer.png")),
    ):
        stats["texturesOpaquePct"][label] = _opaque_fill_pct(p)

    # Canonical flora (Style A feathery 1024px shrubs/ferns + G3 zero-alpha 3D ribbon grass!)
    flora = {}
    for spec in flora_models:
        fid = spec["id"]
        is_grass = spec["category"] == "grass"
        if is_grass:
            mats = [bf.make_ribbon_grass_mat(f"{fid}_Ribbon", spec)]
            fn = bf.build_grass_3d_ribbons
        else:
            imgs = rts._flora_imgs_from_disk(spec, flora_dir)
            if imgs is None:
                imgs = bf.bake_flora_textures(spec, flora_dir)
            fol_mat = bf.make_preview_mat(f"{fid}_Foliage", imgs, spec["evergreen"], spec["snowCap"], is_twig=False, root_blend=False)
            if spec["category"] == "shrub":
                mats = [bf.make_wood_mat(f"{fid}_Wood", spec["wood"]), fol_mat]
                if imgs["twigs"] is not None:
                    mats.append(bf.make_preview_mat(f"{fid}_Twigs", imgs["twigs"], evergreen=True, snow_cap=spec["snowCap"] * 0.75, is_twig=True))
            else:
                mats = [fol_mat]
            fn = bf.build_shrub if spec["category"] == "shrub" else bf.build_fern
        made = []
        for v in range(spec["variants"]):
            seed = zlib.crc32(f"{fid}:{v}".encode())
            rng_h = random.Random(seed)
            h = bf.lerp(spec["height"][0], spec["height"][1], rng_h.random())
            r = bf.lerp(spec["radius"][0], spec["radius"][1], rng_h.random())
            mb0 = fn(spec, random.Random(seed), h, r, 0)
            mb1 = fn(spec, random.Random(seed + 13), h, r, 1)
            o0 = mb0.to_object(f"{fid}_v{v}_LOD0", mats)
            o1 = mb1.to_object(f"{fid}_v{v}_LOD1", mats)
            made.append({"variant": v, "height": round(h, 3), "radius": round(r, 3), "lod0": o0, "lod1": o1})
        flora[fid] = made
        stats["flora"][fid] = {
            "category": spec["category"],
            "trisLOD0": _tri_count(made[0]["lod0"]),
            "trisLOD1": _tri_count(made[0]["lod1"]),
            "alphaCardM2": _alpha_card_area(made[0]["lod0"]),
        }

    originals = (
        [o for vs in trees.values() for mv in vs for o in mv["lods"]]
        + [m[k] for vs in flora.values() for m in vs for k in ("lod0", "lod1")]
    )
    for o in originals:
        o.hide_render = True

    return species, seasons, trees, flora, flora_models, originals, stats


def render_texture_sheet(trees_dir, flora_dir, out_path):
    paths = [
        os.path.join(trees_dir, "textures", "engelmann_spruce_spray.png"),
        os.path.join(flora_dir, "textures", "west_juniper_summer.png"),
        os.path.join(trees_dir, "textures", "sugar_maple_leaves_summer.png"),
        os.path.join(trees_dir, "textures", "engelmann_spruce_bark.png"),
    ]
    tile = 512
    pad = 16
    W = tile * 2 + pad * 3
    H = tile * 2 + pad * 3
    canvas = np.full((H, W, 4), (0.16, 0.20, 0.24, 1.0), dtype=np.float32)
    for idx, p in enumerate(paths):
        if not os.path.exists(p):
            continue
        img = bpy.data.images.load(p, check_existing=False)
        w, h = img.size
        px = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        px = np.flipud(px.reshape(h, w, 4))
        bpy.data.images.remove(img)
        sub = px[::max(1, h // tile), ::max(1, w // tile)][:tile, :tile]
        yy, xx = np.mgrid[0:sub.shape[0], 0:sub.shape[1]]
        chk = (((xx // 24) + (yy // 24)) % 2 == 0)[..., None]
        bg = np.where(chk, np.array([0.46, 0.54, 0.64]), np.array([0.38, 0.46, 0.56])).astype(np.float32)
        a = sub[..., 3:4]
        comp = sub[..., :3] * a + bg * (1.0 - a)
        r, c = divmod(idx, 2)
        y0 = pad + r * (tile + pad)
        x0 = pad + c * (tile + pad)
        canvas[y0:y0 + sub.shape[0], x0:x0 + sub.shape[1], :3] = comp
    out_img = bpy.data.images.new("Rev3Textures", W, H, alpha=True)
    out_img.pixels.foreach_set(np.flipud(canvas).ravel())
    out_img.filepath_raw = out_path
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)
    print("rendered", out_path, flush=True)


def render_trail_suite(species, seasons, trees, flora, originals, out_dir):
    states = [
        ("summer",    "summer",      "summer",     "#4F6E2B", "#628238", 0.00),
        ("autumn",    "autumn",      "autumn",     "#63543C", "#78664A", 0.00),
        ("earlysnow", "late-autumn", "early-snow", "#6A5B44", "#7C6B52", 0.22),
        ("midwinter", "winter",      "winter",     "#6A5D4C", "#7A6D5C", 1.00),
    ]
    for tag, ts, fs, g_a, g_b, snow_depth in states:
        apply_season_state(species, seasons, ts, fs, g_a)
        rng = random.Random(2026)

        # Flanking mixed forest & glade pocket (using all 3 variants!)
        tree_spots = []
        for _ in range(96):
            for _try in range(20):
                side = -1 if rng.random() < 0.5 else 1
                x = side * rng.uniform(19.0, 34.0)
                y = rng.uniform(-34.0, 38.0)
                min_sep = 7.0 if (side > 0 and -8.0 <= y <= 20.0) else 4.4
                if all(math.hypot(x - qx, y - qy) > min_sep for qx, qy in tree_spots):
                    tree_spots.append((x, y))
                    sid = rng.choice(["engelmann_spruce", "subalpine_fir", "engelmann_spruce", "sugar_maple"] if side < 0
                                     else ["sugar_maple", "sugar_maple", "engelmann_spruce", "subalpine_fir"])
                    o = rng.choice(trees[sid])["lods"][0]
                    rp.place(o, (x, y, rts.terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.86, 1.12))
                    break

        if snow_depth < 0.5:
            # Dense velvety 10-15 cm G3 mowed turf (0.60 m grid — 100% buried under 22 cm early snow!)
            for gx, gy in scatter_grid(-17.5, -0.8, -14.0, 26.0, 0.60, rng, jitter=0.38):
                rp.place(rng.choice(flora["grass_mowed"])["lod0"], (gx, gy, rts.terrain_z(gx, gy)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(1.05, 1.32))
            # Continuous sweeping golden-tipped G3 meadow drifts on right unmowed run
            for gx, gy in scatter_grid(0.8, 17.5, -14.0, 26.0, 0.72, rng, jitter=0.38):
                rp.place(rng.choice(flora["grass_unmowed"])["lod0"], (gx, gy, rts.terrain_z(gx, gy)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(0.96, 1.24))
                drift = 0.5 + 0.5 * math.sin(gx * 0.28 + gy * 0.14) * math.cos(gy * 0.20 - 0.5)
                if drift > 0.32:
                    rp.place(rng.choice(flora["grass_tall_alpine"])["lod0"],
                             (gx + rng.uniform(-0.22, 0.22), gy + rng.uniform(-0.22, 0.22), rts.terrain_z(gx, gy)),
                             rot=rng.uniform(0, 6.28), scale=rng.uniform(0.96, 1.24))
            for jx, jy in ((5.8, 3.5), (10.2, 11.0), (4.4, 15.5), (11.8, -2.2), (14.5, 18.0)):
                rp.place(rng.choice(flora["west_juniper"])["lod0"], (jx, jy, rts.terrain_z(jx, jy)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(0.82, 1.08))
            for _ in range(72):
                side = -1 if rng.random() < 0.45 else 1
                x = side * rng.uniform(18.5, 31.0)
                y = rng.uniform(-20.0, 28.0)
                pool = flora["west_juniper"] if side < 0 else (flora["east_hobblebush"] + flora["glade_fern"])
                rp.place(rng.choice(pool)["lod0"], (x, y, rts.terrain_z(x, y)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))

        g_mat = make_terrain_mat(f"TrailGround_{tag}", g_a, g_b, is_snow=False)
        strata = rp.flat_material("TrailStrata", rp.srgb("#6B6660"))
        rts.make_slope_mesh("TrailGround", -36, 36, -36, 42, 0.0, 48, 52, g_mat, strata)
        if snow_depth > 0.01:
            sn_mat = make_terrain_mat(f"TrailSnow_{tag}", "#EBF1F8", "#F7FAFE", is_snow=True)
            rts.make_slope_mesh("TrailSnow", -36, 36, -36, 42, snow_depth, 48, 52, sn_mat)

        for by in (-14, -2, 10, 22):
            rts.add_bamboo_pole(0.0, by, snow_depth)
        rp.skier(-5.2, 1.0, rts.terrain_z(-5.2, 1.0) + snow_depth)
        rp.skier(5.2, 2.5, rts.terrain_z(5.2, 2.5) + snow_depth)
        rp.skier(16.8, 7.0, rts.terrain_z(16.8, 7.0) + snow_depth)

        rp.sun(elevation=27, azimuth=-46)
        rp.setup_render(2200, 1240, samples=64)

        if tag in ("summer", "earlysnow"):
            eye_target = (0.4, 5.5, rts.terrain_z(0.4, 5.5) + snow_depth + 1.45)
            rp.persp_camera(eye_target, 18.5, 13.5, -7.0, lens=35)
            rp.render(os.path.join(out_dir, f"rev3-trail-skier-{tag}.png"))

        tyc_target = (1.5, 4.0, rts.terrain_z(1.5, 4.0) + snow_depth + 3.5)
        rp.persp_camera(tyc_target, 74.0, 32.0, -18.0, lens=38)
        rp.render(os.path.join(out_dir, f"rev3-trail-tycoon-{tag}.png"))
        rp.clear_scene(originals)


def render_panorama_suite(species, seasons, trees, flora, originals, out_dir):
    """Wide Panoramic Ski Resort Vista (140 m x 160 m): twin runs, center wooded island, ~280 mixed trees & 10 skiers."""
    for tag, ts, fs, g_a, g_b, snow_depth in (
        ("summer",    "summer", "summer", "#4D6D29", "#608236", 0.00),
        ("autumn",    "autumn", "autumn", "#60503A", "#766246", 0.00),
        ("midwinter", "winter", "winter", "#6A5D4C", "#7A6D5C", 1.00),
    ):
        apply_season_state(species, seasons, ts, fs, g_a)
        rng = random.Random(777)

        def in_left_run(x, y):
            cx = -21.0 + 3.2 * math.sin(y * 0.032)
            return abs(x - cx) < 12.8 and -68.0 <= y <= 80.0

        def in_right_run(x, y):
            cx = 21.0 + 3.8 * math.sin(y * 0.028 + 1.1)
            return abs(x - cx) < 12.8 and -68.0 <= y <= 80.0

        # Place ~280 lush mixed trees across dense flanking forests, center tree island, and sparse glade pockets!
        placed = []
        target_trees = 285
        for _ in range(1600):
            if len(placed) >= target_trees:
                break
            x = rng.uniform(-70.0, 70.0)
            y = rng.uniform(-64.0, 88.0)
            left = in_left_run(x, y)
            right = in_right_run(x, y)
            if left:
                continue  # Wide mowed cruiser stays completely open!
            if right:
                # Sparse scenic glade pocket inside the upper/right portion of the natural run
                if not (15.0 <= y <= 55.0 and rng.random() < 0.08):
                    continue
                min_sep = 8.2
            else:
                min_sep = 5.0 if abs(x) < 12.0 else 4.6
            if all(math.hypot(x - qx, y - qy) > min_sep for qx, qy in placed):
                placed.append((x, y))
                if x < -12.0:
                    sid = rng.choice(["engelmann_spruce", "engelmann_spruce", "subalpine_fir", "subalpine_fir", "sugar_maple"])
                elif x > 12.0:
                    sid = rng.choice(["sugar_maple", "sugar_maple", "engelmann_spruce", "subalpine_fir", "engelmann_spruce"])
                else:
                    sid = rng.choice(["engelmann_spruce", "subalpine_fir", "sugar_maple"])
                # Mix LOD0 in foreground/midground with LOD1 for far upper slope to keep render brisk
                lod_idx = 0 if y < 48.0 else 1
                o = rng.choice(trees[sid])["lods"][lod_idx]
                rp.place(o, (x, y, pano_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.84, 1.18))

        # Populate continuous G3 meadows across the twin ski runs in snow-free seasons (winter is under 1 m snowpack)
        if snow_depth < 0.5:
            for gx, gy in scatter_grid(-35.0, 35.0, -56.0, 74.0, 1.45, rng, jitter=0.38):
                if in_left_run(gx, gy):
                    rp.place(rng.choice(flora["grass_mowed"])["lod0"], (gx, gy, pano_z(gx, gy)),
                             rot=rng.uniform(0, 6.28), scale=rng.uniform(1.32, 1.68))
                elif in_right_run(gx, gy):
                    sid = "grass_tall_alpine" if (math.sin(gx * 0.22 + gy * 0.11) > -0.15) else "grass_unmowed"
                    rp.place(rng.choice(flora[sid])["lod0"], (gx, gy, pano_z(gx, gy)),
                             rot=rng.uniform(0, 6.28), scale=rng.uniform(1.22, 1.56))
            # Understory brush along center island & run margins
            for _ in range(95):
                x = rng.uniform(-42.0, 42.0)
                y = rng.uniform(-50.0, 66.0)
                if in_left_run(x, y):
                    continue
                pool = flora["west_juniper"] if x < 0 else (flora["east_hobblebush"] + flora["west_juniper"] + flora["glade_fern"])
                rp.place(rng.choice(pool)["lod0"], (x, y, pano_z(x, y)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(0.95, 1.32))

        g_mat = make_terrain_mat(f"PanoGround_{tag}", g_a, g_b, is_snow=False)
        strata = rp.flat_material("PanoStrata", rp.srgb("#6B6660"))
        make_pano_slope("PanoGround", -72, 72, -70, 92, 0.0, 64, 70, g_mat, strata)
        if snow_depth > 0.01:
            sn_mat = make_terrain_mat(f"PanoSnow_{tag}", "#EBF1F8", "#F7FAFE", is_snow=True)
            make_pano_slope("PanoSnow", -72, 72, -70, 92, snow_depth, 64, 70, sn_mat)

        # Boundary bamboo poles along both edges of the manicured left cruiser
        for by in range(-44, 68, 16):
            cx = -21.0 + 3.2 * math.sin(by * 0.032)
            for dx in (-12.4, 12.4):
                px = cx + dx
                add_pole_at(px, by, pano_z(px, by) + snow_depth)

        # 10 skiers across both runs for instant resort-scale context
        for sx, sy in (
            (-23.0, -28.0), (-18.5, -14.0), (-24.5, 4.0), (-17.2, 22.0), (-21.0, 42.0),
            (18.5, -24.0), (24.0, -8.0), (19.5, 12.0), (25.5, 28.0), (21.5, 48.0),
        ):
            rp.skier(sx, sy, pano_z(sx, sy) + snow_depth)

        rp.sun(elevation=26, azimuth=-48)
        rp.setup_render(2400, 1280, samples=64)
        target = (0.0, 10.0, pano_z(0.0, 10.0) + snow_depth + 4.0)
        rp.persp_camera(target, 132.0, 28.0, -16.0, lens=34)
        rp.render(os.path.join(out_dir, f"rev3-panorama-{tag}.png"))
        rp.clear_scene(originals)
        print(f"[rev3] panorama {tag}: placed {len(placed)} trees", flush=True)


def render_rev3(trees_dir, flora_dir, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    rp.GRADE = GRADE

    species, seasons, trees, flora, flora_models, originals, stats = build_assets(trees_dir, flora_dir)
    with open(os.path.join(out_dir, "rev3_stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)
    print("[rev3] stats:", json.dumps(stats), flush=True)

    # 0. High-res 1024px texture diagnostic sheet
    render_texture_sheet(trees_dir, flora_dir, os.path.join(out_dir, "rev3-textures.png"))

    # 1. Conifers Winter Lineup (all 3 variants? Pair spruce v1 + fir v1 + spruce v2 for lush variety check!)
    apply_season_state(species, seasons, "winter", "winter", "#EBF1F8")
    rp.place(trees["engelmann_spruce"][0]["lods"][0], (-9.5, 0.0, 0.0), rot=0.35)
    rp.place(trees["engelmann_spruce"][1]["lods"][0], (-3.2, 0.0, 0.0), rot=1.05)
    rp.place(trees["subalpine_fir"][0]["lods"][0], (3.4, 0.0, 0.0), rot=0.55)
    rp.place(trees["subalpine_fir"][2]["lods"][0], (9.4, 0.0, 0.0), rot=1.35)
    rp.label("Engelmann Spruce (Style A+)", -6.35, -6.8, -0.75, size=0.88, colour="#FFFFFF")
    rp.label("Subalpine Fir (Style A+)", 6.4, -6.8, -0.75, size=0.88, colour="#FFFFFF")
    rp.skier(0.0, -4.8, 0.0)
    rp.slab(-15.5, 15.5, -6.6, 6.6, depth=1.6, top=rp.SNOW)
    rp.sun(elevation=28, azimuth=-44)
    rp.setup_render(2400, 1200, samples=64)
    rp.ortho_camera(0.0, 9.8, 33.0, tilt=8.0)
    rp.render(os.path.join(out_dir, "rev3-conifers-winter-lineup.png"))
    rp.clear_scene(originals)

    # 2. Conifer 6 m Close-Ups (Winter pillowy snow blanket + Summer lush emerald compound boughs)
    for tag, ts, fs, top_c in (
        ("winter", "winter", "winter", rp.SNOW),
        ("summer", "summer", "summer", rp.srgb("#557432")),
    ):
        apply_season_state(species, seasons, ts, fs, "#557432")
        rp.place(trees["engelmann_spruce"][1]["lods"][0], (-3.4, 0.0, 0.0), rot=0.4)
        rp.place(trees["subalpine_fir"][1]["lods"][0], (3.4, 0.0, 0.0), rot=0.7)
        rp.label("Engelmann Spruce", -3.4, -4.6, 0.4, size=0.62, colour="#FFFFFF")
        rp.label("Subalpine Fir", 3.4, -4.6, 0.4, size=0.62, colour="#FFFFFF")
        rp.skier(0.0, -3.2, 0.0)
        rp.slab(-9.5, 9.5, -5.2, 5.2, depth=1.0, top=top_c)
        rp.sun(elevation=26, azimuth=-42)
        rp.setup_render(2200, 1240, samples=64)
        rp.persp_camera((0.0, 0.0, 5.2), 14.5, 9.0, 0.0, lens=45)
        rp.render(os.path.join(out_dir, f"rev3-conifers-{tag}-closeup.png"))
        rp.clear_scene(originals)

    # 3. Sugar Maple 3-Season Trio (v0, v1, v2 side-by-side showing lush dome & clean winter skeleton!)
    for tag, ts, fs, top_c in (
        ("summer", "summer", "summer", rp.srgb("#567632")),
        ("autumn", "autumn", "autumn", rp.srgb("#6C5B44")),
        ("winter", "winter", "winter", rp.SNOW),
    ):
        apply_season_state(species, seasons, ts, fs, "#567632")
        for vi, cx in enumerate((-13.5, 0.0, 13.5)):
            rp.place(trees["sugar_maple"][vi]["lods"][0], (cx, 0.0, 0.0), rot=0.25 + vi * 0.9)
            rp.label(f"Sugar Maple v{vi}", cx, -7.8, -0.75, size=0.88, colour="#FFFFFF")
        rp.skier(6.7, -5.8, 0.0)
        rp.slab(-22.0, 22.0, -7.6, 7.6, depth=1.6, top=top_c)
        rp.sun(elevation=28, azimuth=-44)
        rp.setup_render(2400, 1240, samples=64)
        rp.ortho_camera(0.0, 10.6, 46.0, tilt=8.0)
        rp.render(os.path.join(out_dir, f"rev3-maple-{tag}.png"))
        rp.clear_scene(originals)

    # 4. Canonical Flora Lineup (Style A shrubs/fern + G3 zero-alpha 3D ribbon grass) — Summer & Winter
    for tag, ts, fs, ground_hex, top_c in (
        ("summer", "summer", "summer", "#5E7A38", rp.srgb("#5E7A38")),
        ("winter", "winter", "winter", "#EBF1F8", rp.SNOW),
    ):
        apply_season_state(species, seasons, ts, fs, ground_hex)
        x = 0.0
        for m in flora_models:
            fid = m["id"]
            o = flora[fid][0]["lod0"]
            step = max(m["radius"][1] * 1.15, 1.05)
            x += step
            rp.place(o, (x, 0.0, 0.0), rot=0.45)
            rp.label(m["name"], x, -2.85, -0.32, size=0.26, colour="#FFFFFF")
            x += step + 0.45
        rp.skier(x + 1.1, -0.5, 0.0)
        rp.slab(-1.4, x + 2.5, -2.8, 2.8, depth=0.65, top=top_c)
        rp.sun(elevation=28, azimuth=-45)
        rp.setup_render(2600, 1000, samples=64)
        rp.ortho_camera((x + 0.5) * 0.5, 0.55, x + 5.0, tilt=12.0)
        rp.render(os.path.join(out_dir, f"rev3-flora-lineup-{tag}.png"))
        rp.clear_scene(originals)

    # 5. 18-deg Sloped Trail (Skier-Eye Summer & Early Snow + Tycoon 4-season)
    render_trail_suite(species, seasons, trees, flora, originals, out_dir)

    # 6. Wide Panoramic Ski Resort Vista (140 m x 160 m across Summer, Autumn, Midwinter)
    render_panorama_suite(species, seasons, trees, flora, originals, out_dir)


def main():
    global GRADE
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {argv[i][2:]: argv[i + 1] for i in range(0, len(argv) - 1, 2) if argv[i].startswith("--")}
    trees_dir = os.path.abspath(opts.get("trees", os.path.join(TREES_DIR, "out")))
    flora_dir = os.path.abspath(opts.get("flora", os.path.join(HERE, "out")))
    out_dir = os.path.abspath(opts.get("out", os.path.join(HERE, "out", "rev3_verify")))
    GRADE = opts.get("grade", "bluebird").lower() != "plain"
    rp.FAST = opts.get("fast", "0").lower() in ("1", "true", "on")
    render_rev3(trees_dir, flora_dir, out_dir)


if __name__ == "__main__":
    main()
