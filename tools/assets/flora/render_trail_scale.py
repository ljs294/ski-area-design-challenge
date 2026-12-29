"""At-scale sloped ski-trail review suite combining pilot trees & regional ground flora (Gate 1 Rev 1).

    blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/render_trail_scale.py -- \
        --trees DIR --flora DIR --out DIR [--grade bluebird|plain] [--fast 1]

Builds an 18-degree sloped mountain terrain (70 m wide x 80 m long) with:
  - Left lane (-20..-1 m): Mowed ski run (grass_mowed turf, clear of brush)
  - Right lane (+1..+20 m): Unmowed natural run (grass_unmowed + grass_tall_alpine + encroaching shrubs)
  - Flanking slopes (-35..-20 m & +20..+35 m): Mixed Engelmann spruce, Subalpine fir, Sugar maple + glade understory
    (glade_fern, west_juniper, east_hobblebush) + orange trail-edge bamboo poles + 1.8 m skiers for exact scale.

Renders 2 cameras (15 m Skier-Eye & 65 m Tycoon Altitude) across 4 states:
  summer, autumn, earlysnow (20 cm real elevated snow sheet + dormant straw grass), midwinter (100 cm snowpack).
"""
import json
import math
import os
import random
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
TREES_DIR = os.path.abspath(os.path.join(HERE, "..", "trees"))
sys.path.insert(0, HERE)
sys.path.insert(0, TREES_DIR)

import build_trees as bt  # noqa: E402
import build_flora as bf  # noqa: E402
import render_preview as rp  # noqa: E402
import render_flora as rf  # noqa: E402

GRADE = True
SLOPE_DEG = 18.0
SLOPE_TAN = math.tan(math.radians(SLOPE_DEG))


def terrain_z(x, y):
    """Smooth 18-degree mountain slope rising toward +Y with gentle natural cross-fall undulation."""
    return y * SLOPE_TAN + 0.45 * math.sin(x * 0.09) * math.cos(y * 0.07)


def make_slope_mesh(name, x0, x1, y0, y1, z_offset, nx, ny, mat, strata_mat=None):
    """Create a smooth sloped terrain surface (or elevated snow shell) with optional diorama rock skirt."""
    mesh = bpy.data.meshes.new(name)
    verts, faces = [], []
    for iy in range(ny + 1):
        y = y0 + (y1 - y0) * iy / ny
        for ix in range(nx + 1):
            x = x0 + (x1 - x0) * ix / nx
            verts.append((x, y, terrain_z(x, y) + z_offset))
    row = nx + 1
    for iy in range(ny):
        for ix in range(nx):
            a = iy * row + ix
            faces.append((a, a + 1, a + row + 1, a + row))
    mats = [0] * len(faces)

    if strata_mat is not None:
        base_z = terrain_z(0, y0) - 3.5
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


def add_bamboo_pole(x, y, snow_z=0.0):
    """A 2.2 m safety-orange trail boundary bamboo pole (classic ski-area scale cue)."""
    z = terrain_z(x, y) + snow_z
    bpy.ops.mesh.primitive_cylinder_add(radius=0.025, depth=2.1, location=(x, y, z + 1.0))
    pole = bpy.context.object
    pole.data.materials.append(rp.flat_material("SafetyOrange", rp.srgb("#E86018")))
    return pole


def load_assets(trees_dir, flora_dir):
    """Build pilot trees & ground flora in-memory (reusing cached textures from trees_dir/flora_dir)."""
    species_all = json.load(open(os.path.join(TREES_DIR, "species.json"), encoding="utf-8"))["species"]
    pilot_ids = {"engelmann_spruce", "subalpine_fir", "sugar_maple"}
    species = [s for s in species_all if s["id"] in pilot_ids]

    flora_all = json.load(open(os.path.join(HERE, "flora.json"), encoding="utf-8"))["models"]
    flora_models = [m for m in flora_all if m.get("pilot")]

    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)

    # Reuse already-baked textures on disk if present (saves ~40 s in Colab!).
    def load_or_build_trees():
        built, seasons = {}, {}
        for sp in species:
            near, far, seas = _tree_mats_from_disk(sp, trees_dir)
            if near is None:
                built[sp["id"]], seasons[sp["id"]] = bt.build_species(sp, trees_dir)
                continue
            made = []
            for v in range(3):
                seed = __import__("zlib").crc32(f"{sp['id']}:{v}".encode())
                lo, hi = sp["height"]
                h = bt.lerp(lo, hi, random.Random(seed).random())
                spv = sp
                if "variantWidth" in sp:
                    spv = dict(sp, crownRadius=sp["crownRadius"] * sp["variantWidth"][v])
                if "variantBase" in sp:
                    spv = dict(spv, crownBase=sp["crownBase"] * sp["variantBase"][v])
                if isinstance(sp.get("lowLimbs"), list):
                    spv = dict(spv, lowLimbs=sp["lowLimbs"][v])
                fn = bt.build_conifer if sp["form"] == "conifer" else bt.build_deciduous
                mb = fn(spv, random.Random(seed), bt.LODS[0], h)
                o = mb.to_object(f"{sp['id']}_v{v}_LOD0", near)
                made.append({"variant": v, "height": round(h, 2), "objects": [o]})
            built[sp["id"]], seasons[sp["id"]] = made, seas
        return built, seasons

    def load_or_build_flora():
        built = {}
        for spec in flora_models:
            imgs = _flora_imgs_from_disk(spec, flora_dir)
            if imgs is None:
                built[spec["id"]] = bf.build_model(spec, flora_dir)
                continue
            fol_mat = bf.make_preview_mat(f"{spec['id']}_Foliage", imgs, spec["evergreen"], spec["snowCap"], is_twig=False)
            if spec["category"] == "shrub":
                mats = [bf.make_wood_mat(f"{spec['id']}_Wood", spec["wood"]), fol_mat]
                if imgs["twigs"] is not None:
                    mats.append(bf.make_preview_mat(f"{spec['id']}_Twigs", imgs["twigs"], evergreen=True, snow_cap=spec["snowCap"] * 0.75, is_twig=True))
            else:
                mats = [fol_mat]
            fn = bf.build_shrub if spec["category"] == "shrub" else (bf.build_fern if spec["category"] == "fern" else bf.build_grass_tuft)
            made = []
            for v in range(spec["variants"]):
                seed = __import__("zlib").crc32(f"{spec['id']}:{v}".encode())
                rng_h = random.Random(seed)
                h = bf.lerp(spec["height"][0], spec["height"][1], rng_h.random())
                r = bf.lerp(spec["radius"][0], spec["radius"][1], rng_h.random())
                mb = fn(spec, random.Random(seed), h, r, 0)
                o = mb.to_object(f"{spec['id']}_v{v}_LOD0", mats)
                made.append({"variant": v, "height": round(h, 3), "radius": round(r, 3), "objects": [o]})
            built[spec["id"]] = made
        return built

    trees, seasons = load_or_build_trees()
    flora = load_or_build_flora()
    return species, trees, seasons, flora_models, flora


def _load_img(path, data=False):
    if not os.path.exists(path):
        return None
    img = bpy.data.images.load(path, check_existing=True)
    if data:
        img.colorspace_settings.name = "Non-Color"
    return img


def _tree_mats_from_disk(sp, out_dir):
    td = os.path.join(out_dir, "textures")
    sid = sp["id"]
    b_img = _load_img(os.path.join(td, f"{sid}_bark.png"))
    bn_img = _load_img(os.path.join(td, f"{sid}_bark_normal.png"), data=True)
    if not b_img or not bn_img:
        return None, None, {}
    bark = bt.material(f"{sid}_Bark", b_img, 0.65, normal=bn_img)
    if sp["form"] != "deciduous":
        sp_img = _load_img(os.path.join(td, f"{sid}_spray.png"))
        sp_n = _load_img(os.path.join(td, f"{sid}_spray_normal.png"), data=True)
        sp_m = _load_img(os.path.join(td, f"{sid}_spray_mask.png"), data=True)
        if not sp_img or not sp_n or not sp_m:
            return None, None, {}
        near = [bark, bt.material(f"{sid}_Foliage", sp_img, 1.0, cutout=True, leaf=True, normal=sp_n, mask=sp_m)]
        return near, near, {}
    ls = _load_img(os.path.join(td, f"{sid}_leaves_summer.png"))
    la = _load_img(os.path.join(td, f"{sid}_leaves_autumn.png"))
    ln = _load_img(os.path.join(td, f"{sid}_leaves_normal.png"), data=True)
    lm = _load_img(os.path.join(td, f"{sid}_leaves_mask.png"), data=True)
    tw = _load_img(os.path.join(td, f"{sid}_twigs.png"))
    twn = _load_img(os.path.join(td, f"{sid}_twigs_normal.png"), data=True)
    twm = _load_img(os.path.join(td, f"{sid}_twigs_mask.png"), data=True)
    if not (ls and la and ln and lm and tw):
        return None, None, {}
    mats = [
        bark,
        bt.material(f"{sid}_Leaves", ls, 0.0, cutout=True, leaf=True, img2=la, normal=ln, mask=lm),
        bt.material(f"{sid}_Twigs", tw, 0.55, cutout=True, normal=twn, mask=twm),
        bt.material(f"{sid}_LeavesKept", la, 0.0, cutout=True, leaf=True, normal=ln, mask=lm),
    ]
    return mats, mats, {"summer": ls, "autumn": la}


def _flora_imgs_from_disk(spec, out_dir):
    td = os.path.join(out_dir, "textures")
    sid = spec["id"]
    s = _load_img(os.path.join(td, f"{sid}_summer.png"))
    a = _load_img(os.path.join(td, f"{sid}_autumn.png"))
    w = _load_img(os.path.join(td, f"{sid}_winter.png"))
    n = _load_img(os.path.join(td, f"{sid}_normal.png"), data=True)
    m = _load_img(os.path.join(td, f"{sid}_mask.png"), data=True)
    if not (s and a and w and n and m):
        return None
    twigs = None
    if spec["category"] == "shrub" and not spec["evergreen"]:
        ta = _load_img(os.path.join(td, f"{sid}_twigs.png"))
        tn = _load_img(os.path.join(td, f"{sid}_twigs_normal.png"), data=True)
        tm = _load_img(os.path.join(td, f"{sid}_twigs_mask.png"), data=True)
        if not (ta and tn and tm):
            return None
        twigs = {"albedo": ta, "normal": tn, "mask": tm}
    return {"summer": s, "autumn": a, "winter": w, "normal": n, "mask": m, "twigs": twigs}


def populate_trail(trees, flora):
    """Populate the 70 m x 80 m sloped ski trail: Left=Mowed, Right=Unmowed (med+tall+shrubs), Sides=Forest+Glade."""
    rng = random.Random(2026)

    # 1. Flanking forest & glade trees (clear of the 38 m wide ski trail in x = [-19, +19]).
    tree_spots = []
    tree_ids = [k for k in ("engelmann_spruce", "subalpine_fir", "sugar_maple") if k in trees]
    for _ in range(95):
        for _try in range(20):
            side = -1 if rng.random() < 0.5 else 1
            x = side * rng.uniform(19.5, 34.0)
            y = rng.uniform(-34.0, 38.0)
            # Carve an open glade pocket on the right flank (x > 20, y in [-8..22]) with wider tree spacing.
            min_sep = 7.2 if (side > 0 and -8.0 <= y <= 22.0) else 4.4
            if all(math.hypot(x - qx, y - qy) > min_sep for qx, qy in tree_spots):
                tree_spots.append((x, y))
                # Slight west/east flavor: conifers slightly heavier on left, maples prominent on right edge.
                if side < 0:
                    sid = rng.choice(["engelmann_spruce", "subalpine_fir", "engelmann_spruce", "sugar_maple"])
                else:
                    sid = rng.choice(["sugar_maple", "sugar_maple", "engelmann_spruce", "subalpine_fir"])
                if sid not in trees:
                    sid = rng.choice(tree_ids)
                o = rng.choice(trees[sid])["objects"][0]
                rp.place(o, (x, y, terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.12))
                break

    # 2. Left trail lane (-18.5 .. -1.0): MOWED ski run (dense manicured short turf, zero shrubs).
    if "grass_mowed" in flora:
        for _ in range(520):
            x = rng.uniform(-18.2, -1.2)
            y = rng.uniform(-24.0, 32.0)
            o = rng.choice(flora["grass_mowed"])["objects"][0]
            rp.place(o, (x, y, terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.25))

    # 3. Right trail lane (+1.0 .. +18.5): UNMOWED natural run (medium + tall alpine grass + encroaching brush).
    unmowed_grass = [k for k in ("grass_unmowed", "grass_tall_alpine", "grass_tall_alpine") if k in flora]
    if unmowed_grass:
        for _ in range(460):
            x = rng.uniform(1.2, 18.2)
            y = rng.uniform(-24.0, 32.0)
            sid = rng.choice(unmowed_grass)
            o = rng.choice(flora[sid])["objects"][0]
            rp.place(o, (x, y, terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.22))
    shrubs = [k for k in ("west_juniper", "east_hobblebush") if k in flora]
    if shrubs:
        for _ in range(26):
            x = rng.uniform(2.5, 18.0)
            y = rng.uniform(-22.0, 30.0)
            sid = "west_juniper" if (x < 10.0 and "west_juniper" in flora) else rng.choice(shrubs)
            o = rng.choice(flora[sid])["objects"][0]
            rp.place(o, (x, y, terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.75, 1.05))

    # 4. Flanking forest & glade understory (ferns, Western juniper on left flank, Eastern hobblebush on right glade).
    for _ in range(130):
        side = -1 if rng.random() < 0.45 else 1
        x = side * rng.uniform(18.5, 32.0)
        y = rng.uniform(-22.0, 30.0)
        if side < 0:
            pool = [k for k in ("west_juniper", "west_juniper", "glade_fern", "grass_unmowed") if k in flora]
        else:
            pool = [k for k in ("east_hobblebush", "east_hobblebush", "glade_fern", "glade_fern", "grass_tall_alpine") if k in flora]
        if pool:
            o = rng.choice(flora[rng.choice(pool)])["objects"][0]
            rp.place(o, (x, y, terrain_z(x, y)), rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.18))


def render_trail_suite(trees_dir, flora_dir, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    rp.GRADE = GRADE
    rf.GRADE = GRADE
    species, trees, seasons, flora_models, flora = load_assets(trees_dir, flora_dir)
    originals = [o for m in trees.values() for v in m for o in v["objects"]] + [o for m in flora.values() for v in m for o in v["objects"]]
    for o in originals:
        o.hide_render = True

    states = [
        ("summer",    "summer",     "summer",     rp.srgb("#5E7D38"), 0.00),
        ("autumn",    "autumn",     "autumn",     rp.srgb("#6C5B44"), 0.00),
        ("earlysnow", "late-autumn", "early-snow", rp.srgb("#6D5E4A"), 0.22),
        ("midwinter", "winter",     "winter",     rp.srgb("#6A5D4C"), 1.00),
    ]

    for tag, tree_season, flora_season, base_col, snow_depth in states:
        rp.set_season(species, seasons, tree_season)
        # In early snow, give conifers a partial dusting (0.45 snow load).
        if tag == "earlysnow":
            for m in bpy.data.materials:
                if m.use_nodes and "SnowLoad" in m.node_tree.nodes and not any(k in m.name for k in ("grass_", "fern", "west_", "east_")):
                    m.node_tree.nodes["SnowLoad"].outputs[0].default_value = 0.55 if not m.name.endswith("_Leaves") else 0.0
        rf._set_flora_season(flora_season)

        populate_trail(trees, flora)
        strata = rp.flat_material("TrailStrata", rp.srgb("#6B6660"))
        make_slope_mesh("TrailGround", -36, 36, -36, 42, 0.0, 48, 52, rp.flat_material("Ground_" + tag, base_col), strata)
        if snow_depth > 0.01:
            make_slope_mesh("SnowShell", -36, 36, -36, 42, snow_depth, 48, 52, rp.flat_material("Snow_" + tag, rp.SNOW))

        # Scale cues: orange bamboo center divider (mowed vs unmowed) + skiers on both lanes!
        for by in (-14, -2, 10, 22):
            add_bamboo_pole(0.0, by, snow_depth)
        rp.skier(-6.0, -4.0, terrain_z(-6.0, -4.0) + snow_depth)
        rp.skier(5.5, -2.0, terrain_z(5.5, -2.0) + snow_depth)
        rp.skier(17.5, 6.0, terrain_z(17.5, 6.0) + snow_depth)

        rp.sun(elevation=27, azimuth=-46)

        # Camera 1: Skier-Eye / Trail-Side (~15-20 m looking slightly upslope across Mowed left vs Unmowed right).
        rp.setup_render(2400, 1350, samples=72)
        eye_target = (0.5, 5.0, terrain_z(0.5, 5.0) + snow_depth + 1.8)
        rp.persp_camera(eye_target, 22.0, 14.0, -8.0, lens=35)
        rp.render(os.path.join(out_dir, f"trail-skier-{tag}.png"))

        # Camera 2: Tycoon Altitude (~68 m elevated 3/4 view showing full trail width, forest edge & glade).
        tyc_target = (1.5, 4.0, terrain_z(1.5, 4.0) + snow_depth + 3.5)
        rp.persp_camera(tyc_target, 74.0, 32.0, -18.0, lens=38)
        rp.render(os.path.join(out_dir, f"trail-tycoon-{tag}.png"))

        rp.clear_scene(originals)


def main():
    global GRADE
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opts = {argv[i][2:]: argv[i + 1] for i in range(0, len(argv) - 1, 2) if argv[i].startswith("--")}
    trees_dir = os.path.abspath(opts.get("trees", os.path.join(TREES_DIR, "out")))
    flora_dir = os.path.abspath(opts.get("flora", os.path.join(HERE, "out")))
    out_dir = os.path.abspath(opts.get("out", os.path.join(HERE, "out", "trail_scale")))
    GRADE = opts.get("grade", "bluebird").lower() != "plain"
    rp.FAST = opts.get("fast", "0").lower() in ("1", "true", "on")
    render_trail_suite(trees_dir, flora_dir, out_dir)


if __name__ == "__main__":
    main()
