"""Bluebird-graded Cycles review renders for regional ground flora (Rev 1).

Shots:
  flora-lineup-summer.png                 all built ground flora side-by-side + 1.8 m skier + clean front labels
  flora-lineup-autumn.png                 same in peak autumn
  flora-lineup-winter.png                 same in midwinter snow (snow-capped juniper + forked winter hobblebush twigs)
  flora-mowed-vs-unmowed-summer.png       Mowed vs Unmowed (med+tall grass) vs Glade Understory in summer
  flora-mowed-vs-unmowed-earlysnow.png    same with dormant golden-straw grass + physical 20 cm snow slab
  flora-western-vs-eastern-autumn.png     Western Brush patch vs Eastern Brush patch in autumn
"""
import os
import random

import bpy
from mathutils import Vector

import render_preview as rp

GRADE = True


def _set_flora_season(season, ground_rgba=None):
    """Drive AutumnMix, WinterMix (dormant straw), SnowLoad, GroundTint, and LeafShow across flora & G3 ribbons."""
    autumn = 1.0 if season == "autumn" else 0.0
    winter_straw = 1.0 if season in ("early-snow", "winter") else 0.0
    snow = 1.0 if season == "winter" else (0.65 if season == "early-snow" else 0.0)
    if ground_rgba is None:
        ground_rgba = rp.srgb("#5E7A38") if season == "summer" else (rp.srgb("#6B5A45") if season == "autumn" else rp.SNOW)
    # In winter, deciduous shrub leaves drop (twigs stay visible because twig mat is evergreen); in early snow grass stays visible in dormant straw.
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        nodes = m.node_tree.nodes
        if "AutumnMix" in nodes:
            nodes["AutumnMix"].outputs[0].default_value = autumn
        if "WinterMix" in nodes:
            nodes["WinterMix"].outputs[0].default_value = winter_straw
        if "SnowLoad" in nodes:
            nodes["SnowLoad"].outputs[0].default_value = snow
        if "GroundTint" in nodes:
            nodes["GroundTint"].outputs[0].default_value = ground_rgba
        if "LeafShow" in nodes:
            is_grass_or_fern = any(k in m.name for k in ("grass_", "fern", "wildflower"))
            if season == "winter":
                nodes["LeafShow"].outputs[0].default_value = 0.0
            elif season == "early-snow":
                nodes["LeafShow"].outputs[0].default_value = 1.0 if is_grass_or_fern else 0.15
            else:
                nodes["LeafShow"].outputs[0].default_value = 1.0


def _render_graded(path):
    rp.GRADE = GRADE
    rp.render(path)


def render_all(models, built, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    rp.GRADE = GRADE
    originals = [o for ms in built.values() for m in ms for o in m["objects"]]
    for o in originals:
        o.hide_render = True

    # 1. Lineup across summer, autumn, winter with cleanly visible labels on the strata bar.
    grounds = {"summer": rp.srgb("#5E7A38"), "autumn": rp.srgb("#6B5A45"), "winter": rp.SNOW}
    for season in ("summer", "autumn", "winter"):
        _set_flora_season(season)
        x = 0.0
        for m in models:
            sid = m["id"]
            o = built[sid][0]["objects"][0]
            step = max(m["radius"][1] * 1.15, 1.05)
            x += step
            rp.place(o, (x, 0, 0), rot=0.45)
            rp.label(m["name"], x, -2.85, -0.32, size=0.26, colour="#FFFFFF")
            x += step + 0.45
        rp.skier(x + 1.1, -0.5)
        rp.slab(-1.4, x + 2.5, -2.8, 2.8, depth=0.65, top=grounds[season])
        rp.sun(elevation=28, azimuth=-45)
        rp.setup_render(2600, 1000, samples=64)
        rp.ortho_camera((x + 0.5) * 0.5, 0.55, x + 5.0, tilt=12.0)
        _render_graded(os.path.join(out_dir, f"flora-lineup-{season}.png"))
        rp.clear_scene(originals)

    # 2. Mowed Trail vs Unmowed Trail (med + tall alpine grass) vs Glade Floor (summer + real 20 cm early snow!).
    has_strip = all(k in built for k in ("grass_mowed", "grass_unmowed"))
    if has_strip:
        for season, ground_c, snow_z, fname in (
            ("summer", rp.srgb("#5C7C36"), 0.0, "flora-mowed-vs-unmowed-summer.png"),
            ("early-snow", rp.srgb("#E8EEF5"), 0.22, "flora-mowed-vs-unmowed-earlysnow.png"),
        ):
            _set_flora_season(season)
            rng = random.Random(29)
            # Left [-10.5..-3.5]: Mowed Trail (dense lush short turf).
            for _ in range(130):
                p = Vector((rng.uniform(-10.2, -3.7), rng.uniform(-6.2, 6.2), 0.0))
                rp.place(rng.choice(built["grass_mowed"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.25))
            # Center [-3.5..3.5]: Unmowed Trail (medium + new tall alpine grass + encroaching juniper).
            unmowed_pool = ["grass_unmowed"] + (["grass_tall_alpine"] * 2 if "grass_tall_alpine" in built else [])
            for _ in range(110):
                sid = rng.choice(unmowed_pool)
                p = Vector((rng.uniform(-3.3, 3.3), rng.uniform(-6.2, 6.2), 0.0))
                rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.2))
            if "west_juniper" in built:
                for _ in range(6):
                    p = Vector((rng.uniform(-3.0, 3.0), rng.uniform(-5.5, 5.5), 0.0))
                    rp.place(rng.choice(built["west_juniper"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.70, 0.95))
            # Right [3.5..10.5]: Glade Understory.
            glade_pool = [k for k in ("glade_fern", "glade_fern", "east_hobblebush", "west_juniper", "grass_unmowed") if k in built]
            for _ in range(65):
                sid = rng.choice(glade_pool)
                p = Vector((rng.uniform(3.7, 10.2), rng.uniform(-6.2, 6.2), 0.0))
                rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))

            rp.label("Mowed Trail", -7.0, -7.05, -0.45, size=0.65, colour="#FFFFFF")
            rp.label("Unmowed (Med+Tall)", 0.0, -7.05, -0.45, size=0.65, colour="#FFFFFF")
            rp.label("Glade Understory", 7.0, -7.05, -0.45, size=0.65, colour="#FFFFFF")
            rp.skier(-7.0, -4.5, snow_z)
            # Base ground slab + physical elevated snow shell in early-snow so mowed grass is realistically buried!
            rp.slab(-11, 11, -7, 7, depth=1.0, top=rp.srgb("#6C5F49") if snow_z > 0 else ground_c)
            if snow_z > 0:
                mesh = bpy.data.meshes.new("EarlySnowSheet")
                v = [(-11, -7, snow_z), (11, -7, snow_z), (11, 7, snow_z), (-11, 7, snow_z),
                     (-11, -7, 0), (11, -7, 0), (11, 7, 0), (-11, 7, 0)]
                mesh.from_pydata(v, [], [(0, 1, 2, 3), (4, 5, 1, 0), (5, 6, 2, 1), (6, 7, 3, 2), (7, 4, 0, 3)])
                mesh.materials.append(rp.flat_material("EarlySnowMat", rp.SNOW))
                o = bpy.data.objects.new("EarlySnowSheet", mesh)
                bpy.context.scene.collection.objects.link(o)
            rp.sun(elevation=26, azimuth=-42)
            rp.setup_render(2400, 1200, samples=72)
            rp.persp_camera((0, 0, 0.55), 21.0, 26, -12, lens=38)
            _render_graded(os.path.join(out_dir, fname))
            rp.clear_scene(originals)

    # 3. Western Brush vs Eastern Brush patch comparison (autumn).
    west = [m["id"] for m in models if m["region"] == "western"]
    east = [m["id"] for m in models if m["region"] == "eastern"]
    if west and east:
        _set_flora_season("autumn")
        rng = random.Random(41)
        for _ in range(18):
            sid = rng.choice(west)
            p = Vector((rng.uniform(-8.5, -1.2), rng.uniform(-4.5, 4.5), 0.0))
            rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))
        for _ in range(18):
            sid = rng.choice(east)
            p = Vector((rng.uniform(1.2, 8.5), rng.uniform(-4.5, 4.5), 0.0))
            rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))
        gpool = [k for k in ("grass_unmowed", "grass_tall_alpine") if k in built]
        for _ in range(55):
            sid = rng.choice(gpool)
            p = Vector((rng.uniform(-8.5, 8.5), rng.uniform(-4.5, 4.5), 0.0))
            rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.75, 1.05))
        rp.label("Western Brush", -4.8, -5.55, -0.4, size=0.65, colour="#FFFFFF")
        rp.label("Eastern Brush", 4.8, -5.55, -0.4, size=0.65, colour="#FFFFFF")
        rp.skier(0.0, -3.5)
        rp.slab(-9.5, 9.5, -5.5, 5.5, depth=0.9, top=rp.srgb("#6B5A45"))
        rp.sun(elevation=26, azimuth=-48)
        rp.setup_render(2400, 1150, samples=72)
        rp.persp_camera((0, 0, 0.6), 18.5, 24, -10, lens=38)
        _render_graded(os.path.join(out_dir, "flora-western-vs-eastern-autumn.png"))
        rp.clear_scene(originals)
