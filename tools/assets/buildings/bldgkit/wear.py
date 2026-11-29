"""Wear for the base art style (AS1): baked per face corner into the "AO" colour attribute's G and B, next to the
ambient occlusion in R (liftkit/ao.py, which must run first).

  G  grime: splash and dirt near the ground (height above grade) plus dirt gathering where the corner is occluded
  B  fade: how much sun and weather the corner sees (up-facing, facing the building's sunny side, open to the sky)

Both are 0 to 1. The game's shader reads only R today, so an FBX with wear looks the same in game until phase 6 teaches
it G and B. A building without wear keeps G = B = R, as the AO bake leaves them, and its materials ignore them
(liftkit/materials.make(wear=False)), so nothing made before the base style changes.
"""
from mathutils import Vector

from liftkit import frame


def bake(objects, ground_w=0.0, splash=0.9, sun=(0.0, 1.0, 0.0), grime_ao=0.6, splash_k=0.8):
    """objects: one LOD's meshes (world transforms applied). ground_w: the grade's height (m, Blender z). splash: the
    height (m) the ground splash reaches. sun: the sunny side as a lift-frame direction (u, v, w)."""
    s = frame.b(sun)
    s.z = 0.0
    s = s.normalized() if s.length > 1e-6 else Vector((0.0, 0.0, 0.0))
    for o in objects:
        mesh = o.data
        mw = o.matrix_world
        nm = mw.to_3x3().inverted().transposed()
        col = mesh.color_attributes.get("AO")
        vals = [0.0] * (4 * len(mesh.loops))
        col.data.foreach_get("color", vals)
        for loop in mesh.loops:
            i = loop.index * 4
            ao = vals[i]
            p = mw @ mesh.vertices[loop.vertex_index].co
            n = (nm @ mesh.corner_normals[loop.index].vector).normalized()
            h = max(0.0, p.z - ground_w)
            near = max(0.0, 1.0 - h / splash) ** 1.5 * (1.0 if n.z > -0.5 else 0.3)   # undersides catch little splash
            grime = min(1.0, splash_k * near + grime_ao * (1.0 - ao))
            fade = 0.25 + 0.45 * max(n.z, 0.0) + 0.30 * max(n.dot(s), 0.0)
            vals[i + 1] = grime
            vals[i + 2] = min(1.0, fade) * ao
        col.data.foreach_set("color", vals)
