"""Gate 1 Rev 2 Style Shootout renderer (3 Tree/Shrub Styles A/B/C x 3 Continuous Grass Carpets G1/G2/G3).

    blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/render_style_study.py -- \
        --trees DIR --flora DIR --out DIR [--grade bluebird|plain] [--fast 1]

Produces side-by-side Bluebird-graded Cycles renders + shootout_stats.json:
  Tree/Shrub Shootout (Style A Alpine Postcard | Style B Hybrid Sculpted-Tycoon | Style C Cozy Diorama Sculpted):
    - shootout-conifers-winter-lineup.png
    - shootout-conifers-winter-closeup.png
    - shootout-conifers-summer-closeup.png
    - shootout-juniper-summer.png / shootout-juniper-winter.png
    - shootout-maple-summer.png / shootout-maple-autumn.png / shootout-maple-winter.png
  Grass Carpet Shootout (Skier-Eye on 18-deg sloped trail across bamboo divider):
    - shootout-grass-G1-summer.png / shootout-grass-G1-earlysnow.png  (Continuous multi-layer curved blade-fans)
    - shootout-grass-G2-summer.png / shootout-grass-G2-earlysnow.png  (Full lush uniform alpine meadow)
    - shootout-grass-G3-summer.png / shootout-grass-G3-earlysnow.png  (Zero-alpha 3D curved blade ribbons)
  Full At-Scale Tycoon Trail Hero Scenes (65 m Tycoon Altitude):
    - hero-trail-styleA-midwinter.png / hero-trail-styleA-autumn.png
    - hero-trail-styleB-midwinter.png / hero-trail-styleB-autumn.png
    - hero-trail-styleC-midwinter.png / hero-trail-styleC-autumn.png
  Diagnostics:
    - shootout-textures.png (1024px conifer spray, juniper spray, maple leaves, Voronoi bark)
    - shootout_stats.json   (exact triangle counts & alpha-card area per style/option)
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
import style_builders as sb       # noqa: E402

GRADE = True


def _tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def _alpha_card_area(obj):
    """Estimate alpha-tested card area (m^2) by checking if material has an alpha MixShader fed by a texture."""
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


def make_terrain_mat(name, col_a_hex, col_b_hex, is_snow=False):
    """Procedural variegated alpine terrain or sparkling snowpack shader (eliminates flat plastic ground!)."""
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
    n_macro.inputs["Scale"].default_value = 0.16 if not is_snow else 0.08
    n_macro.inputs["Detail"].default_value = 5.0
    n_macro.inputs["Roughness"].default_value = 0.62
    link(tc.outputs["Object"], n_macro.inputs["Vector"])

    n_micro = nt.nodes.new("ShaderNodeTexNoise")
    n_micro.inputs["Scale"].default_value = 2.8 if not is_snow else 18.0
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
    """Cleanly drive tree, sculpted puff, 3D snow cushion, flora card, and 3D ribbon grass shaders independently."""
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
        is_flora = any(nm.startswith(p) for p in ("grass_", "west_", "east_", "glade_", "meadow_", "G3_"))

        if nm == "SnowCushion3D":
            nodes["SnowLoad"].outputs[0].default_value = 1.0 if winter_trees else (0.50 if early_snow else 0.0)
            continue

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
                is_grass = any(k in nm for k in ("grass_", "fern", "G3_"))
                if flora_season == "winter":
                    nodes["LeafShow"].outputs[0].default_value = 0.0
                elif early_snow:
                    nodes["LeafShow"].outputs[0].default_value = 1.0 if is_grass else 0.15
                else:
                    nodes["LeafShow"].outputs[0].default_value = 1.0
            continue

        # Tree & sculpted tree materials
        if "SnowLoad" in nodes:
            if nm.endswith("_Bark"):
                sn = 0.60 if winter_trees else (0.25 if early_snow else 0.0)
            elif nm.endswith("_Twigs"):
                sn = 0.55 if winter_trees else (0.25 if early_snow else 0.0)
            elif nm.endswith("_Leaves") or nm.endswith("_LeavesKept") or "_Puff_" in nm:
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


def scatter_grid(x0, x1, y0, y1, spacing, rng, jitter=0.40):
    """Stratified jittered-grid (blue-noise-like) sampling for continuous, non-patchy grass carpets."""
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


def build_all_study_assets(trees_dir, flora_dir):
    """Load/bake textures and build Styles A/B/C for spruce, fir, maple, juniper + G1/G2 & G3 grass variants."""
    species_all = json.load(open(os.path.join(TREES_DIR, "species.json"), encoding="utf-8"))["species"]
    pilot_tree_ids = ("engelmann_spruce", "subalpine_fir", "sugar_maple")
    species = [s for s in species_all if s["id"] in pilot_tree_ids]
    sp_map = {s["id"]: s for s in species}

    flora_all = json.load(open(os.path.join(HERE, "flora.json"), encoding="utf-8"))["models"]
    flora_specs = {m["id"]: m for m in flora_all if m.get("pilot")}

    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)

    # 1. Load or bake tree materials
    tree_mats, seasons = {}, {}
    for sp in species:
        near, far, seas = rts._tree_mats_from_disk(sp, trees_dir)
        if near is None:
            near, far, seas = bt.species_materials(sp, trees_dir)
        tree_mats[sp["id"]] = near
        seasons[sp["id"]] = seas

    # 2. Build Styles A, B, C for each pilot tree (2 representative heights per style for variety in hero trail)
    styled_trees = {st: {} for st in ("A", "B", "C")}
    stats = {"trees": {}, "juniper": {}, "grass": {}}

    for sid in pilot_tree_ids:
        sp = sp_map[sid]
        stats["trees"][sid] = {}
        for st in ("A", "B", "C"):
            objs = []
            for v in range(2):
                seed = zlib.crc32(f"{sid}:rev2:{v}".encode())
                lo, hi = sp["height"]
                h = bt.lerp(lo, hi, 0.45 if v == 0 else 0.72)
                spv = dict(sp)
                if "variantWidth" in sp:
                    spv["crownRadius"] = sp["crownRadius"] * sp["variantWidth"][v]
                if "variantBase" in sp:
                    spv["crownBase"] = sp["crownBase"] * sp["variantBase"][v]
                if isinstance(sp.get("lowLimbs"), list):
                    spv["lowLimbs"] = sp["lowLimbs"][v]
                if sp["form"] == "conifer":
                    o = sb.build_conifer_styled(spv, seed, h, tree_mats[sid], style_id=st)
                else:
                    o = sb.build_deciduous_styled(spv, seed, h, tree_mats[sid], style_id=st)
                objs.append(o)
            styled_trees[st][sid] = objs
            stats["trees"][sid][f"style_{st}"] = {
                "tris_v0": _tri_count(objs[0]),
                "tris_v1": _tri_count(objs[1]),
                "alpha_card_m2_v0": _alpha_card_area(objs[0]),
            }

    # 3. Load or bake flora materials + build card flora (G1/G2) + G3 ribbon grass + Styles A/B/C juniper
    flora_card = {}
    flora_g3 = {}
    styled_juniper = {}

    for fid, spec in flora_specs.items():
        imgs = rts._flora_imgs_from_disk(spec, flora_dir)
        if imgs is None:
            imgs = bf.bake_flora_textures(spec, flora_dir)
        is_grass = spec["category"] == "grass"
        fol_mat = bf.make_preview_mat(f"{fid}_Foliage", imgs, spec["evergreen"], spec["snowCap"], is_twig=False, root_blend=is_grass)
        if spec["category"] == "shrub":
            mats = [bf.make_wood_mat(f"{fid}_Wood", spec["wood"]), fol_mat]
            if imgs["twigs"] is not None:
                mats.append(bf.make_preview_mat(f"{fid}_Twigs", imgs["twigs"], evergreen=True, snow_cap=spec["snowCap"] * 0.75, is_twig=True))
        else:
            mats = [fol_mat]

        if fid == "west_juniper":
            for st in ("A", "B", "C"):
                seed = zlib.crc32(f"{fid}:rev2:0".encode())
                o = sb.build_juniper_styled(spec, seed, 0.74, 1.12, mats, style_id=st)
                styled_juniper[st] = o
                stats["juniper"][f"style_{st}"] = {
                    "tris": _tri_count(o),
                    "alpha_card_m2": _alpha_card_area(o),
                }
            flora_card[fid] = [styled_juniper["A"]]
        else:
            fn = bf.build_shrub if spec["category"] == "shrub" else (bf.build_fern if spec["category"] == "fern" else bf.build_grass_tuft)
            objs = []
            for v in range(spec["variants"]):
                seed = zlib.crc32(f"{fid}:{v}".encode())
                rng_h = random.Random(seed)
                h = bf.lerp(spec["height"][0], spec["height"][1], rng_h.random())
                r = bf.lerp(spec["radius"][0], spec["radius"][1], rng_h.random())
                mb = fn(spec, random.Random(seed), h, r, 0)
                objs.append(mb.to_object(f"{fid}_v{v}_card", mats))
            flora_card[fid] = objs
            if is_grass:
                stats["grass"][f"{fid}_G1G2_curved_card"] = {
                    "tris": _tri_count(objs[0]),
                    "alpha_card_m2": _alpha_card_area(objs[0]),
                }
                # Also build G3 zero-alpha 3D blade ribbons!
                rmat = bf.make_ribbon_grass_mat(f"G3_{fid}_Ribbon", spec)
                g3_objs = []
                for v in range(spec["variants"]):
                    seed = zlib.crc32(f"{fid}:g3:{v}".encode())
                    rng_h = random.Random(seed)
                    h = bf.lerp(spec["height"][0], spec["height"][1], rng_h.random())
                    r = bf.lerp(spec["radius"][0], spec["radius"][1], rng_h.random())
                    mb3 = bf.build_grass_3d_ribbons(spec, random.Random(seed), h, r, 0)
                    g3_objs.append(mb3.to_object(f"G3_{fid}_v{v}", [rmat]))
                flora_g3[fid] = g3_objs
                stats["grass"][f"{fid}_G3_3d_ribbon"] = {
                    "tris": _tri_count(g3_objs[0]),
                    "alpha_card_m2": _alpha_card_area(g3_objs[0]),
                }

    originals = (
        [o for st in styled_trees.values() for lst in st.values() for o in lst]
        + list(styled_juniper.values())
        + [o for lst in flora_card.values() for o in lst]
        + [o for lst in flora_g3.values() for o in lst]
    )
    for o in originals:
        o.hide_render = True

    return species, seasons, styled_trees, styled_juniper, flora_card, flora_g3, originals, stats


def render_texture_sheet(trees_dir, flora_dir, out_path):
    """Compose a 2x2 high-res 1024px diagnostic sheet: Spruce spray | Juniper spray | Maple leaf | Voronoi bark."""
    paths = [
        ("Spruce 1024px Spray", os.path.join(trees_dir, "textures", "engelmann_spruce_spray.png")),
        ("Juniper 1024px Spray", os.path.join(flora_dir, "textures", "west_juniper_summer.png")),
        ("Maple 1024px Leaves", os.path.join(trees_dir, "textures", "sugar_maple_leaves_summer.png")),
        ("Spruce 1024px Voronoi Bark", os.path.join(trees_dir, "textures", "engelmann_spruce_bark.png")),
    ]
    tile = 512
    pad = 16
    W = tile * 2 + pad * 3
    H = tile * 2 + pad * 3
    canvas = np.full((H, W, 4), (0.16, 0.20, 0.24, 1.0), dtype=np.float32)

    for idx, (_title, p) in enumerate(paths):
        if not os.path.exists(p):
            continue
        img = bpy.data.images.load(p, check_existing=False)
        w, h = img.size
        px = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        px = np.flipud(px.reshape(h, w, 4))
        bpy.data.images.remove(img)
        # Downsample cleanly by stride if > tile
        step_y = max(1, h // tile)
        step_x = max(1, w // tile)
        sub = px[::step_y, ::step_x][:tile, :tile]
        # Composite over soft sky-slate checkerboard so feathery alpha gaps are unmistakably visible!
        yy, xx = np.mgrid[0:sub.shape[0], 0:sub.shape[1]]
        chk = (((xx // 24) + (yy // 24)) % 2 == 0)[..., None]
        bg = np.where(chk, np.array([0.46, 0.54, 0.64]), np.array([0.38, 0.46, 0.56])).astype(np.float32)
        a = sub[..., 3:4]
        comp = sub[..., :3] * a + bg * (1.0 - a)
        r = idx // 2
        c = idx % 2
        y0 = pad + r * (tile + pad)
        x0 = pad + c * (tile + pad)
        canvas[y0:y0 + sub.shape[0], x0:x0 + sub.shape[1], :3] = comp

    out_img = bpy.data.images.new("ShootoutTextures", W, H, alpha=True)
    out_img.pixels.foreach_set(np.flipud(canvas).ravel())
    out_img.filepath_raw = out_path
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)
    print("rendered", out_path, flush=True)


def render_grass_option(option_id, species, seasons, styled_trees, styled_juniper, flora_card, flora_g3, originals, out_dir):
    """Render identical 18-deg sloped Skier-Eye trail view comparing G1, G2, or G3 in summer & early snow."""
    grass_src = flora_g3 if option_id == "G3" else flora_card
    for tag, tree_s, flora_s, g_hex_a, g_hex_b, snow_depth in (
        ("summer",    "summer",      "summer",     "#4F6E2B", "#628238", 0.00),
        ("earlysnow", "late-autumn", "early-snow", "#6A5B44", "#7C6B52", 0.22),
    ):
        apply_season_state(species, seasons, tree_s, flora_s, g_hex_a)
        rng = random.Random(303)

        # Background flanking trees (Style B for cozy alpine context behind the trail)
        for x, y, sid in (
            (-18.5, 10, "engelmann_spruce"), (-20.0, 22, "subalpine_fir"), (-17.5, 30, "sugar_maple"),
            (18.5, 8, "sugar_maple"), (19.5, 18, "engelmann_spruce"), (17.5, 28, "subalpine_fir"),
            (-22.5, 16, "engelmann_spruce"), (22.5, 24, "sugar_maple"),
        ):
            o = styled_trees["B"][sid][0]
            rp.place(o, (x, y, rts.terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.92, 1.08))

        # Left lane (-14.5 .. -0.8): Continuous velvet mowed turf carpet (stratified blue-noise grid!)
        sp_mow = 0.72 if option_id == "G3" else 0.78
        for gx, gy in scatter_grid(-14.5, -0.8, -10.0, 24.0, sp_mow, rng, jitter=0.38):
            o = rng.choice(grass_src["grass_mowed"])
            rp.place(o, (gx, gy, rts.terrain_z(gx, gy)), rot=rng.uniform(0, 6.28), scale=rng.uniform(1.02, 1.32))

        # Right lane (+0.8 .. +14.5): Continuous unmowed alpine meadow (zero bare patchiness!)
        sp_unmow = 0.74 if option_id == "G3" else 0.80
        for gx, gy in scatter_grid(0.8, 14.5, -10.0, 24.0, sp_unmow, rng, jitter=0.38):
            if option_id == "G2":
                # G2: Full lush uniform alpine meadow — continuous tall & medium intermixed 100% evenly!
                sid = "grass_tall_alpine" if rng.random() < 0.70 else "grass_unmowed"
                o = rng.choice(grass_src[sid])
                rp.place(o, (gx, gy, rts.terrain_z(gx, gy)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.96, 1.24))
            else:
                # G1 & G3: Continuous dense medium base everywhere + natural sweeping drifts of tall alpine grass!
                o_med = rng.choice(grass_src["grass_unmowed"])
                rp.place(o_med, (gx, gy, rts.terrain_z(gx, gy)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.95, 1.22))
                drift = 0.5 + 0.5 * math.sin(gx * 0.32 + gy * 0.14) * math.cos(gy * 0.22 - 0.6)
                if drift > 0.34:
                    o_tall = rng.choice(grass_src["grass_tall_alpine"])
                    tx = gx + rng.uniform(-0.25, 0.25)
                    ty = gy + rng.uniform(-0.25, 0.25)
                    rp.place(o_tall, (tx, ty, rts.terrain_z(tx, ty)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.95, 1.22))

        # A few encroaching alpine junipers on right unmowed run for scale & realism
        for jx, jy in ((5.8, 3.5), (10.2, 11.0), (4.4, 15.5), (11.5, -2.0)):
            rp.place(styled_juniper["B"], (jx, jy, rts.terrain_z(jx, jy)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.80, 1.02))

        # Textured procedural 18-deg mountain slope + physical 22 cm snow sheet in early-snow
        g_mat = make_terrain_mat(f"GrassStudyGround_{tag}", g_hex_a, g_hex_b, is_snow=False)
        strata = rp.flat_material("StudyStrata", rp.srgb("#6B6660"))
        rts.make_slope_mesh("StudyGround", -26, 26, -16, 36, 0.0, 42, 46, g_mat, strata)
        if snow_depth > 0.01:
            sn_mat = make_terrain_mat(f"GrassStudySnow_{tag}", "#EBF1F8", "#F7FAFE", is_snow=True)
            rts.make_slope_mesh("StudySnow", -26, 26, -16, 36, snow_depth, 42, 46, sn_mat)

        # Bamboo center divider + skiers on left (mowed) and right (unmowed) for instant scale
        for by in (-6, 2, 10, 18):
            rts.add_bamboo_pole(0.0, by, snow_depth)
        rp.skier(-4.8, 1.0, rts.terrain_z(-4.8, 1.0) + snow_depth)
        rp.skier(4.8, 2.5, rts.terrain_z(4.8, 2.5) + snow_depth)

        rp.sun(elevation=27, azimuth=-46)
        rp.setup_render(2200, 1240, samples=64)
        eye_target = (0.4, 5.5, rts.terrain_z(0.4, 5.5) + snow_depth + 1.45)
        rp.persp_camera(eye_target, 18.5, 13.5, -7.0, lens=35)
        rp.render(os.path.join(out_dir, f"shootout-grass-{option_id}-{tag}.png"))
        rp.clear_scene(originals)


def render_hero_trail_for_style(style_id, species, seasons, styled_trees, styled_juniper, flora_card, originals, out_dir):
    """Full 65 m Tycoon Altitude ski-trail hero scene showcasing Style A, B, or C in Midwinter & Autumn."""
    for tag, tree_s, flora_s, g_a, g_b, snow_depth in (
        ("midwinter", "winter", "winter", "#6A5D4C", "#7A6D5C", 1.00),
        ("autumn",    "autumn", "autumn", "#63543C", "#78664A", 0.00),
    ):
        apply_season_state(species, seasons, tree_s, flora_s, g_a)
        rng = random.Random(2026)

        # Flanking forest & glade trees using the selected Style (A, B, or C)
        tree_spots = []
        for _ in range(88):
            for _try in range(20):
                side = -1 if rng.random() < 0.5 else 1
                x = side * rng.uniform(19.0, 33.5)
                y = rng.uniform(-32.0, 36.0)
                min_sep = 7.0 if (side > 0 and -8.0 <= y <= 20.0) else 4.6
                if all(math.hypot(x - qx, y - qy) > min_sep for qx, qy in tree_spots):
                    tree_spots.append((x, y))
                    if side < 0:
                        sid = rng.choice(["engelmann_spruce", "subalpine_fir", "engelmann_spruce", "sugar_maple"])
                    else:
                        sid = rng.choice(["sugar_maple", "sugar_maple", "engelmann_spruce", "subalpine_fir"])
                    o = rng.choice(styled_trees[style_id][sid])
                    rp.place(o, (x, y, rts.terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.86, 1.12))
                    break

        # Continuous stratified ground flora (only needed in snow-free autumn; winter is under 1 m snowpack)
        if snow_depth < 0.5:
            for gx, gy in scatter_grid(-18.0, -1.0, -22.0, 30.0, 1.15, rng, jitter=0.38):
                rp.place(rng.choice(flora_card["grass_mowed"]), (gx, gy, rts.terrain_z(gx, gy)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(1.15, 1.45))
            for gx, gy in scatter_grid(1.0, 18.0, -22.0, 30.0, 1.18, rng, jitter=0.38):
                sid = "grass_tall_alpine" if rng.random() < 0.55 else "grass_unmowed"
                rp.place(rng.choice(flora_card[sid]), (gx, gy, rts.terrain_z(gx, gy)),
                         rot=rng.uniform(0, 6.28), scale=rng.uniform(1.10, 1.40))
            for _ in range(28):
                x = rng.uniform(2.5, 17.5)
                y = rng.uniform(-20.0, 28.0)
                o = styled_juniper[style_id] if rng.random() < 0.6 else rng.choice(flora_card["east_hobblebush"])
                rp.place(o, (x, y, rts.terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.82, 1.08))
            for _ in range(85):
                side = -1 if rng.random() < 0.45 else 1
                x = side * rng.uniform(18.5, 31.0)
                y = rng.uniform(-20.0, 28.0)
                o = styled_juniper[style_id] if side < 0 else rng.choice(flora_card["east_hobblebush"] + flora_card["glade_fern"])
                rp.place(o, (x, y, rts.terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))

        g_mat = make_terrain_mat(f"HeroGround_{tag}", g_a, g_b, is_snow=False)
        strata = rp.flat_material("HeroStrata", rp.srgb("#6B6660"))
        rts.make_slope_mesh("HeroGround", -36, 36, -34, 40, 0.0, 44, 48, g_mat, strata)
        if snow_depth > 0.01:
            sn_mat = make_terrain_mat(f"HeroSnow_{tag}", "#EBF1F8", "#F7FAFE", is_snow=True)
            rts.make_slope_mesh("HeroSnow", -36, 36, -34, 40, snow_depth, 44, 48, sn_mat)

        for by in (-14, -2, 10, 22):
            rts.add_bamboo_pole(0.0, by, snow_depth)
        rp.skier(-6.0, -4.0, rts.terrain_z(-6.0, -4.0) + snow_depth)
        rp.skier(5.5, -2.0, rts.terrain_z(5.5, -2.0) + snow_depth)

        rp.sun(elevation=27, azimuth=-46)
        rp.setup_render(2200, 1240, samples=64)
        tyc_target = (1.5, 4.0, rts.terrain_z(1.5, 4.0) + snow_depth + 3.5)
        rp.persp_camera(tyc_target, 74.0, 32.0, -18.0, lens=38)
        rp.render(os.path.join(out_dir, f"hero-trail-style{style_id}-{tag}.png"))
        rp.clear_scene(originals)


def render_shootout(trees_dir, flora_dir, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    rp.GRADE = GRADE

    species, seasons, styled_trees, styled_juniper, flora_card, flora_g3, originals, stats = build_all_study_assets(trees_dir, flora_dir)
    with open(os.path.join(out_dir, "shootout_stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, indent=2)
    print("[shootout] stats:", json.dumps(stats), flush=True)

    # 0. High-res 1024px texture diagnostic sheet (Spruce spray, Juniper spray, Maple leaves, Voronoi bark)
    render_texture_sheet(trees_dir, flora_dir, os.path.join(out_dir, "shootout-textures.png"))

    # 1. Conifers Winter Lineup (Style A | Style B | Style C — Spruce + Fir pair each)
    apply_season_state(species, seasons, "winter", "winter", "#EBF1F8")
    xs = {"A": -14.5, "B": 0.0, "C": 14.5}
    titles = {"A": "Style A: Alpine Postcard", "B": "Style B: Hybrid Sculpted", "C": "Style C: Cozy Diorama (0-Alpha)"}
    for st in ("A", "B", "C"):
        cx = xs[st]
        rp.place(styled_trees[st]["engelmann_spruce"][0], (cx - 2.9, 0.0, 0.0), rot=0.35)
        rp.place(styled_trees[st]["subalpine_fir"][0], (cx + 2.9, 0.0, 0.0), rot=0.85)
        rp.label(titles[st], cx, -7.2, -0.75, size=0.92, colour="#FFFFFF")
    rp.skier(0.0, -5.2, 0.0)
    rp.slab(-22.5, 22.5, -7.0, 7.0, depth=1.6, top=rp.SNOW)
    rp.sun(elevation=28, azimuth=-44)
    rp.setup_render(2400, 1200, samples=64)
    rp.ortho_camera(0.0, 9.6, 46.0, tilt=8.0)
    rp.render(os.path.join(out_dir, "shootout-conifers-winter-lineup.png"))
    rp.clear_scene(originals)

    # 2. Conifer Close-Up (6 m tight inspection of Voronoi bark, feathery needles & 3D snow pillows — Winter & Summer!)
    for tag, ts, fs, top_c in (
        ("winter", "winter", "winter", rp.SNOW),
        ("summer", "summer", "summer", rp.srgb("#557432")),
    ):
        apply_season_state(species, seasons, ts, fs, "#557432")
        for st, cx in (("A", -6.4), ("B", 0.0), ("C", 6.4)):
            rp.place(styled_trees[st]["engelmann_spruce"][0], (cx, 0.0, 0.0), rot=0.4)
            rp.label(f"Style {st}", cx, -4.6, 0.4, size=0.72, colour="#FFFFFF")
        rp.skier(0.0, -3.4, 0.0)
        rp.slab(-12.0, 12.0, -5.5, 5.5, depth=1.0, top=top_c)
        rp.sun(elevation=26, azimuth=-42)
        rp.setup_render(2200, 1240, samples=64)
        rp.persp_camera((0.0, 0.0, 4.8), 16.5, 9.0, 0.0, lens=45)
        rp.render(os.path.join(out_dir, f"shootout-conifers-{tag}-closeup.png"))
        rp.clear_scene(originals)

    # 3. Western Alpine Juniper Comparison (Style A | Style B | Style C — Summer & Winter)
    for tag, ts, fs, top_c in (
        ("summer", "summer", "summer", rp.srgb("#567632")),
        ("winter", "winter", "winter", rp.SNOW),
    ):
        apply_season_state(species, seasons, ts, fs, "#567632")
        for st, cx in (("A", -2.8), ("B", 0.0), ("C", 2.8)):
            rp.place(styled_juniper[st], (cx, 0.0, 0.0), rot=0.55)
            rp.label(f"Juniper {st}", cx, -2.05, -0.22, size=0.28, colour="#FFFFFF")
        rp.skier(4.3, -0.4, 0.0)
        rp.slab(-4.6, 5.4, -2.0, 2.0, depth=0.55, top=top_c)
        rp.sun(elevation=28, azimuth=-44)
        rp.setup_render(2000, 960, samples=64)
        rp.persp_camera((0.3, 0.0, 0.55), 8.2, 20.0, -4.0, lens=42)
        rp.render(os.path.join(out_dir, f"shootout-juniper-{tag}.png"))
        rp.clear_scene(originals)

    # 4. Sugar Maple Comparison (Style A | Style B | Style C — Summer, Autumn, Winter)
    for tag, ts, fs, top_c in (
        ("summer", "summer", "summer", rp.srgb("#567632")),
        ("autumn", "autumn", "autumn", rp.srgb("#6C5B44")),
        ("winter", "winter", "winter", rp.SNOW),
    ):
        apply_season_state(species, seasons, ts, fs, "#567632")
        for st, cx in (("A", -15.5), ("B", 0.0), ("C", 15.5)):
            rp.place(styled_trees[st]["sugar_maple"][0], (cx, 0.0, 0.0), rot=0.25)
            rp.label(titles[st], cx, -8.4, -0.75, size=0.92, colour="#FFFFFF")
        rp.skier(0.0, -6.5, 0.0)
        rp.slab(-24.5, 24.5, -8.2, 8.2, depth=1.6, top=top_c)
        rp.sun(elevation=28, azimuth=-44)
        rp.setup_render(2400, 1240, samples=64)
        rp.ortho_camera(0.0, 10.5, 50.0, tilt=8.0)
        rp.render(os.path.join(out_dir, f"shootout-maple-{tag}.png"))
        rp.clear_scene(originals)

    # 5. Continuous Grass Carpet Shootout (G1 | G2 | G3 — Summer & Early Snow)
    for gid in ("G1", "G2", "G3"):
        render_grass_option(gid, species, seasons, styled_trees, styled_juniper, flora_card, flora_g3, originals, out_dir)

    # 6. Full Tycoon Altitude Hero Ski-Trail Scenes (Style A | Style B | Style C — Midwinter & Autumn)
    for st in ("A", "B", "C"):
        render_hero_trail_for_style(st, species, seasons, styled_trees, styled_juniper, flora_card, originals, out_dir)


def main():
    global GRADE
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {argv[i][2:]: argv[i + 1] for i in range(0, len(argv) - 1, 2) if argv[i].startswith("--")}
    trees_dir = os.path.abspath(opts.get("trees", os.path.join(TREES_DIR, "out")))
    flora_dir = os.path.abspath(opts.get("flora", os.path.join(HERE, "out")))
    out_dir = os.path.abspath(opts.get("out", os.path.join(HERE, "out", "style_shootout")))
    GRADE = opts.get("grade", "bluebird").lower() != "plain"
    rp.FAST = opts.get("fast", "0").lower() in ("1", "true", "on")
    render_shootout(trees_dir, flora_dir, out_dir)


if __name__ == "__main__":
    main()
