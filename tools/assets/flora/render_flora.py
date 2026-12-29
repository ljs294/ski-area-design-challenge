"""Bluebird-graded Cycles review renders for regional ground flora (Western brush, Eastern brush, trail/glade grass).

Shots:
  flora-lineup-summer.png        all built ground flora side-by-side in summer + 1.8 m skier for scale
  flora-lineup-autumn.png        same in peak autumn
  flora-lineup-winter.png        same in winter snow (evergreen juniper capped, deciduous bare, grass dusted)
  flora-mowed-vs-unmowed.png     diorama strip comparing Mowed Trail vs Unmowed Trail vs Glade Floor (summer + early snow)
  flora-western-vs-eastern.png   Western Brush patch vs Eastern Brush patch in autumn
"""
import math
import os
import random

import bpy
from mathutils import Vector

import render_preview as rp


def _set_flora_season(season):
    """Drive AutumnMix, SnowLoad, and LeafShow across ground flora preview materials."""
    autumn = 1.0 if season == "autumn" else 0.0
    snow = 1.0 if season == "winter" else (0.35 if season == "early-snow" else 0.0)
    show = 0.0 if season == "winter" else 1.0
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        nodes = m.node_tree.nodes
        if "AutumnMix" in nodes:
            nodes["AutumnMix"].outputs[0].default_value = autumn
        if "SnowLoad" in nodes:
            nodes["SnowLoad"].outputs[0].default_value = snow
        if "LeafShow" in nodes:
            nodes["LeafShow"].outputs[0].default_value = show


def _render_graded(path):
    rp.GRADE = GRADE
    rp.render(path)


GRADE = True


def render_all(models, built, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    rp.GRADE = GRADE
    originals = [o for ms in built.values() for m in ms for o in m["objects"]]
    for o in originals:
        o.hide_render = True
    by_id = {m["id"]: m for m in models}

    # 1. Lineup across summer, autumn, winter.
    grounds = {"summer": rp.srgb("#5E6B3A"), "autumn": rp.srgb("#6B5A45"), "winter": rp.SNOW}
    for season in ("summer", "autumn", "winter"):
        _set_flora_season(season)
        x = 0.0
        for m in models:
            sid = m["id"]
            o = built[sid][0]["objects"][0]
            step = max(m["radius"][1] * 1.4, 1.1)
            x += step
            rp.place(o, (x, 0, 0), rot=0.4)
            rp.label(m["name"], x, -2.6, -0.35, size=0.28)
            x += step + 0.5
        rp.skier(x + 1.2, -0.6)
        rp.slab(-1.5, x + 2.6, -2.8, 2.8, depth=0.6, top=grounds[season])
        rp.sun(elevation=28, azimuth=-45)
        rp.setup_render(2400, 950, samples=64)
        rp.ortho_camera((x + 0.5) * 0.5, 0.65, x + 5.2, tilt=12.0)
        _render_graded(os.path.join(out_dir, f"flora-lineup-{season}.png"))
        rp.clear_scene(originals)

    # 2. Mowed Trail vs Unmowed Trail vs Glade Floor diorama (summer & early thin snow).
    has_strip = all(k in built for k in ("grass_mowed", "grass_unmowed"))
    if has_strip:
        for season, ground_c, fname in (
            ("summer", rp.srgb("#5B6E36"), "flora-mowed-vs-unmowed-summer.png"),
            ("early-snow", rp.srgb("#D6DEE8"), "flora-mowed-vs-unmowed-earlysnow.png"),
        ):
            _set_flora_season(season)
            rng = random.Random(29)
            # Three adjacent 7 m wide strips along X: [-10.5..-3.5] Mowed, [-3.5..3.5] Unmowed, [3.5..10.5] Glade.
            for _ in range(70):
                p = Vector((rng.uniform(-10.0, -3.8), rng.uniform(-6.0, 6.0), 0.0))
                rp.place(rng.choice(built["grass_mowed"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))
            for _ in range(80):
                p = Vector((rng.uniform(-3.2, 3.2), rng.uniform(-6.0, 6.0), 0.0))
                rp.place(rng.choice(built["grass_unmowed"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.2))
            if "west_juniper" in built:
                for _ in range(5):
                    p = Vector((rng.uniform(-3.0, 3.0), rng.uniform(-5.5, 5.5), 0.0))
                    rp.place(rng.choice(built["west_juniper"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.65, 0.9))
            glade_pool = [k for k in ("glade_fern", "east_hobblebush", "west_juniper", "grass_unmowed") if k in built]
            for _ in range(55):
                sid = rng.choice(glade_pool)
                p = Vector((rng.uniform(3.8, 10.0), rng.uniform(-6.0, 6.0), 0.0))
                rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.85, 1.15))

            rp.label("Mowed Trail", -7.0, -6.6, -0.45, size=0.65)
            rp.label("Unmowed Trail", 0.0, -6.6, -0.45, size=0.65)
            rp.label("Glade Understory", 7.0, -6.6, -0.45, size=0.65)
            rp.skier(-7.0, -4.5)
            rp.slab(-11, 11, -7, 7, depth=1.0, top=ground_c)
            rp.sun(elevation=26, azimuth=-42)
            rp.setup_render(2400, 1200, samples=80)
            rp.persp_camera((0, 0, 0.5), 21.0, 26, -12, lens=38)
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
            rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.8, 1.15))
        for _ in range(18):
            sid = rng.choice(east)
            p = Vector((rng.uniform(1.2, 8.5), rng.uniform(-4.5, 4.5), 0.0))
            rp.place(rng.choice(built[sid])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.8, 1.15))
        if "grass_unmowed" in built:
            for _ in range(45):
                p = Vector((rng.uniform(-8.5, 8.5), rng.uniform(-4.5, 4.5), 0.0))
                rp.place(rng.choice(built["grass_unmowed"])["objects"][0], p, rot=rng.uniform(0, 6.28), scale=rng.uniform(0.75, 1.05))
        rp.label("Western Brush", -4.8, -5.2, -0.4, size=0.65)
        rp.label("Eastern Brush", 4.8, -5.2, -0.4, size=0.65)
        rp.skier(0.0, -3.5)
        rp.slab(-9.5, 9.5, -5.5, 5.5, depth=0.9, top=rp.srgb("#6B5A45"))
        rp.sun(elevation=26, azimuth=-48)
        rp.setup_render(2400, 1150, samples=80)
        rp.persp_camera((0, 0, 0.6), 18.5, 24, -10, lens=38)
        _render_graded(os.path.join(out_dir, "flora-western-vs-eastern-autumn.png"))
        rp.clear_scene(originals)
