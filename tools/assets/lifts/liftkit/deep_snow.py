"""Midwinter snow for review renders (art-style-base.md §5): a deep blanket on whatever a model would hold it on.

Review only. The game draws snow as colour; this shows what a deep load would look like on any building or lift.

The model itself says where snow lies: faces whose snow capacity (UV1 x, Style.snow) is at least `cap_min`, that face
up, and that stand at least `above` over the grade (below that people walk, shovel and groom, and the ground's own snow
plane shows the cover). Seen from straight above, each such surface gets a blanket `depth` deep:
- rounded off toward its free level edges (rakes, flat roofs, hoods);
- full depth at an eave (an edge the surface slopes down to), where a cornice curls `cornice` past it and droops;
- full depth against anything higher (a wall, a chimney), with no cornice there;
- never taller than about three times half the surface's width, so a rail cap or a ridge gets a cap, not a wall.

Deterministic: a fixed grid over the model, no randomness; the low waves are sines of position.
"""
import math

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

STEP = 0.35      # two cells further apart in height than this are different surfaces (m)
ROUND = 0.45     # a free level edge rounds off over this distance (m)
EDGE = 0.25      # the share of the depth left at such an edge
MIN_AREA = 0.03  # smaller surfaces carry no blanket (m2)
CLOSE = 6        # passes that close the holes small roof fixtures leave (cells)


def _triangles(objs):
    verts, tris, caps = [], [], []
    for o in objs:
        me = o.data
        if o.type != "MESH" or "Data" not in me.uv_layers:
            continue
        mw = o.matrix_world
        base = len(verts)
        verts.extend(mw @ v.co for v in me.vertices)
        data = me.uv_layers["Data"].data
        me.calc_loop_triangles()
        for t in me.loop_triangles:
            tris.append(tuple(base + i for i in t.vertices))
            caps.append(data[me.polygons[t.polygon_index].loop_start].uv[0])
    return verts, tris, np.array(caps)


def _shift(a, di, dj, fill):
    out = np.full_like(a, fill)
    ni, nj = a.shape
    out[max(di, 0):ni + min(di, 0), max(dj, 0):nj + min(dj, 0)] = a[max(-di, 0):ni + min(-di, 0), max(-dj, 0):nj + min(-dj, 0)]
    return out


N4 = ((1, 0), (-1, 0), (0, 1), (0, -1))
N8 = N4 + ((1, 1), (1, -1), (-1, 1), (-1, -1))


def _distance(mask, seeds, reach):
    """Chamfer distance (cells) inside mask from the seed cells, up to `reach` cells."""
    d = np.where(seeds, 0.5, np.inf)
    for _ in range(int(reach) + 2):
        for di, dj in N8:
            d = np.minimum(d, _shift(d, di, dj, np.inf) + (1.0 if di == 0 or dj == 0 else 1.4142))
        d[~mask] = np.inf
    return d


def _components(ok, z):
    lab = np.zeros(ok.shape, np.int32)
    ni, nj = ok.shape
    n = 0
    for i0, j0 in zip(*np.nonzero(ok)):
        if lab[i0, j0]:
            continue
        n += 1
        lab[i0, j0] = n
        stack = [(i0, j0)]
        while stack:
            i, j = stack.pop()
            zi = z[i, j]
            for di, dj in N4:
                a, b = i + di, j + dj
                if 0 <= a < ni and 0 <= b < nj and ok[a, b] and not lab[a, b] and abs(z[a, b] - zi) < STEP:
                    lab[a, b] = n
                    stack.append((a, b))
    return lab, n


def build(objs, depth, cornice, ground_w, above=1.9, cap_min=0.5, max_cells=220000, name="PhotoRoofSnow"):
    """objs: one LOD's meshes. depth, cornice, above in metres; ground_w: the grade (Blender z), or a function of
    Blender (x, y) giving it on a hill. Returns a mesh object (hidden from render until a deep-snow shot shows it), or
    None when nothing on the model holds deep snow."""
    verts, tris, caps = _triangles(objs)
    if not tris:
        return None
    bvh = BVHTree.FromPolygons(verts, tris)
    grade = ground_w if callable(ground_w) else (lambda x, y: ground_w)

    def floor(x, y):
        return grade(x, y) + above
    hold = [v for t, c in zip(tris, caps) if c >= cap_min for v in (verts[i] for i in t) if v.z >= floor(v.x, v.y)]
    if not hold:
        return None
    pad = cornice + 0.3
    x0, x1 = min(v.x for v in hold) - pad, max(v.x for v in hold) + pad
    y0, y1 = min(v.y for v in hold) - pad, max(v.y for v in hold) + pad
    ztop = max(v.z for v in verts) + 1.0
    cell = min(0.08, max(0.03, math.sqrt((x1 - x0) * (y1 - y0) / max_cells)))
    ni, nj = int(math.ceil((x1 - x0) / cell)), int(math.ceil((y1 - y0) / cell))

    z = np.full((ni, nj), np.nan)
    ok = np.zeros((ni, nj), bool)
    nx, ny = np.zeros((ni, nj)), np.zeros((ni, nj))
    down = Vector((0.0, 0.0, -1.0))
    for i in range(ni):
        x = x0 + (i + 0.5) * cell
        for j in range(nj):
            loc, nor, idx, _ = bvh.ray_cast(Vector((x, y0 + (j + 0.5) * cell, ztop)), down)
            if loc is None:
                continue
            z[i, j] = loc.z
            if nor.z < 0:
                nor = -nor
            if caps[idx] >= cap_min and nor.z >= 0.5 and loc.z >= floor(loc.x, loc.y):
                ok[i, j] = True
                nx[i, j], ny[i, j] = nor.x, nor.y
    zraw = np.where(np.isnan(z), -1e9, z)
    # small fixtures on a roof (snow guards, vent flashings, bolts) hold no snow themselves but sit under the blanket:
    # close the holes they leave where the cell has a hit and most of its neighbours carry snow at about its height
    for _ in range(CLOSE):
        nbr = np.zeros(ok.shape)
        zsum = np.zeros(ok.shape)
        for di, dj in N8:
            o = _shift(ok, di, dj, False)
            nbr += o
            zsum += np.where(o, _shift(zraw, di, dj, 0.0), 0.0)
        zmean = zsum / np.maximum(nbr, 1)
        fill = ~ok & ~np.isnan(z) & (nbr >= 5) & (np.abs(zraw - zmean) < 0.30)
        if not fill.any():
            break
        ok |= fill
        zraw = np.where(fill, zmean, zraw)
        nx = np.where(fill, sum(_shift(nx, di, dj, 0.0) for di, dj in N8) / 8, nx)
        ny = np.where(fill, sum(_shift(ny, di, dj, 0.0) for di, dj in N8) / 8, ny)
    lab, n = _components(ok, zraw)

    out_v, out_f = [], []
    grid = (ni, nj, x0, y0, zraw, nx, ny)
    padc = int(math.ceil(cornice / cell)) + 3
    counts = np.bincount(lab.ravel(), minlength=n + 1)
    for c in range(1, n + 1):
        if counts[c] * cell * cell < MIN_AREA:
            continue
        # work in the surface's own window of the grid
        ci, cj = np.nonzero(lab == c)
        a0, a1 = max(ci.min() - padc, 0), min(ci.max() + padc + 1, grid[0])
        b0, b1 = max(cj.min() - padc, 0), min(cj.max() + padc + 1, grid[1])
        win = (slice(a0, a1), slice(b0, b1))
        M = lab[win] == c
        zraw, nx, ny = grid[4][win], grid[5][win], grid[6][win]
        ni, nj = M.shape
        x0, y0 = grid[2] + a0 * cell, grid[3] + b0 * cell
        ii, jj = np.mgrid[0:ni, 0:nj]
        wx, wy = x0 + (ii + 0.5) * cell, y0 + (jj + 0.5) * cell
        lumps = 1.0 + 0.06 * np.sin(wy * 2.1 + wx * 0.7) + 0.04 * np.sin(wy * 5.3 - wx * 2.9)
        # the surface, smoothed (roof ribs, board gaps)
        zs = np.where(M, zraw, 0.0)
        for _ in range(2):
            acc, cnt = zs.copy(), M.astype(float)
            for di, dj in N8:
                acc += _shift(zs, di, dj, 0.0)
                cnt += _shift(M, di, dj, False)
            zs = np.where(M, acc / np.maximum(cnt, 1), 0.0)
        # its edges: against something higher (full depth, no cornice), an eave (full depth, a cornice), or free and level
        taper_seed = np.zeros_like(M)
        any_edge = np.zeros_like(M)
        source = np.zeros_like(M)
        for di, dj in N4:
            nb_in = _shift(M, di, dj, False)
            nb_z = _shift(zraw, di, dj, -1e9)
            edge = M & ~nb_in
            higher = edge & (nb_z > zs + 0.05)
            eave = edge & ~higher & ((nx * di + ny * dj) > 0.15)
            taper_seed |= edge & ~higher & ~eave
            source |= edge & ~higher
            any_edge |= edge
        reach = ROUND / cell
        dt = _distance(M, taper_seed, reach)
        t = np.clip(dt / reach, 0.0, 1.0)
        d = depth * (EDGE + (1 - EDGE) * t * t * (3 - 2 * t)) * lumps
        da = _distance(M, any_edge, 3 * depth / cell)
        half = np.where(np.isfinite(da), da, 0.0)[M].max() * cell
        d = np.minimum(d, 3.0 * half + 0.03)
        top = np.where(M, zs + d, 0.0)
        bot = np.where(M, zs - 0.01, 0.0)
        S = M.copy()
        # the cornice: grown outward from the free edges over lower ground, each cell keeping its nearest edge cell
        si = np.where(source, ii, -1)
        sj = np.where(source, jj, -1)
        have = source.copy()
        for _ in range(int(math.ceil(cornice / cell)) + 1):
            for di, dj in N8:
                cand = _shift(have, di, dj, False) & ~have & ~M
                if not cand.any():
                    continue
                ci, cj = _shift(si, di, dj, -1), _shift(sj, di, dj, -1)
                a, b = ci[cand], cj[cand]
                free = zraw[cand] < zs[a, b] - 0.10   # nothing in the way at the edge's height
                idx = tuple(x[free] for x in np.nonzero(cand))
                si[idx], sj[idx] = a[free], b[free]
                have[idx] = True
        ring = have & ~M
        if ring.any():
            a, b = si[ring], sj[ring]
            d0 = d[a, b]
            dist = np.hypot(ii[ring] - a, jj[ring] - b) * cell
            f = dist / np.maximum(cornice * d0 / depth, 1e-6)
            keep = f <= 1.0
            idx = tuple(x[keep] for x in np.nonzero(ring))
            f, d0, a, b = f[keep], d0[keep], a[keep], b[keep]
            centre = zs[a, b] + d0 * (0.5 - 0.55 * f * f)
            h = d0 * 0.5 * np.sqrt(np.maximum(0.0, 1 - f * f)) + 0.002
            top[idx], bot[idx] = centre + h, centre - h
            S[idx] = True
        # mesh: a top and a bottom sheet over S sharing grid corners, closed round the outside
        vt = np.zeros((ni + 1, nj + 1))
        vb = np.zeros((ni + 1, nj + 1))
        vc = np.zeros((ni + 1, nj + 1))
        for di, dj in ((0, 0), (1, 0), (0, 1), (1, 1)):
            vt[di:di + ni, dj:dj + nj] += np.where(S, top, 0.0)
            vb[di:di + ni, dj:dj + nj] += np.where(S, bot, 0.0)
            vc[di:di + ni, dj:dj + nj] += S
        used = vc > 0
        vt[used] /= vc[used]
        vb[used] /= vc[used]
        vid = np.full((ni + 1, nj + 1), -1, np.int64)
        k = int(used.sum())
        base = len(out_v)
        vid[used] = base + 2 * np.arange(k)
        ui, uj = np.nonzero(used)
        for i, j, zt, zb in zip(ui, uj, vt[used], vb[used]):
            px, py = x0 + i * cell, y0 + j * cell
            out_v.append((px, py, zt))
            out_v.append((px, py, zb))
        for i, j in zip(*np.nonzero(S)):
            q = [int(vid[i, j]), int(vid[i + 1, j]), int(vid[i + 1, j + 1]), int(vid[i, j + 1])]
            out_f.append(q)
            out_f.append([x + 1 for x in q[::-1]])
            for (di, dj), (p, r) in zip(N4, ((1, 2), (3, 0), (2, 3), (0, 1))):
                a, b = i + di, j + dj
                if not (0 <= a < ni and 0 <= b < nj and S[a, b]):
                    out_f.append([q[p], q[r], q[r] + 1, q[p] + 1])
    if not out_f:
        return None
    me = bpy.data.meshes.new(name)
    me.from_pydata(out_v, [], out_f)
    me.validate()
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    me.shade_smooth()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.hide_render = True
    print(f"deep snow: {len(out_f)} faces on a {grid[0]} x {grid[1]} grid of {cell * 100:.0f} cm cells", flush=True)
    return ob
