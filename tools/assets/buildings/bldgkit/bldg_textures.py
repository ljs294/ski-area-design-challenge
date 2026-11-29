"""The building detail atlas bldg_trim.png (base art style, AS1): lift_trim.png's layout and slots, with weathered
versions of the tiles buildings wear.

Same channels as liftkit/textures.py (RG normal, B cavity, A brightness; 0.5 neutral) and the same tile slots, so a
face's UV0 works with either atlas. Only the tiles below differ; every other slot is lift_trim's own. A building made
in the base style is rendered with this atlas; lift_trim.png never changes for a building.

What weathering adds, all in the brightness and cavity channels (the colour itself is the palette's):
- board-to-board tone strong enough to see (real stained boards differ by about a tenth in brightness);
- sun-bleached grain and fine checking along each board;
- vertical drip streaks under the courses and down painted trim;
- chalky mottling on paint.
Deterministic: fixed seeds, periodic over each tile.
"""
import numpy as np

from liftkit import textures as lt

T = lt.T


def _streaks(name, strength):
    """Vertical drip streaks: long along y, narrow across x, mostly darkening, periodic."""
    s = lt._aniso(name, 1.6, 60)
    return -np.clip(s - 0.6, 0, None) * strength


def _tile(name):
    x, y = lt._grid()
    ones = np.ones((T, T))
    if name == "paint":   # chalky, mottled, with faint drips (trim, roofing, doors)
        h = lt._noise("wpaint_h", 1.6) * 0.35
        bright = 1 + lt._noise("wpaint_b", 20) * 0.05 + lt._noise("wpaint_c", 3) * 0.02 + _streaks("wpaint_s", 0.10)
        return h, bright, ones - np.clip(-lt._noise("wpaint_p", 1) - 2.4, 0, 1) * 0.2, 0.6
    if name == "lap":   # weathered lap siding: strong tone per course, bleached grain, checks, drips under the butts
        by = y * 7 / T
        k = np.floor(by).astype(int) % 7
        f = by - np.floor(by)
        shadow = f > 0.90
        grain = lt._aniso("wlap_g", 22, 0.8)
        checks = np.clip(-lt._aniso("wlap_k", 40, 0.5) - 2.0, 0, 1)
        tone = np.array([0.08, -0.05, 0.03, -0.09, 0.05, -0.02, 0.07])[k]
        h = -f * 2.2 + grain * 0.18 - checks * 0.6
        bright = 1 + tone + grain * 0.07 - checks * 0.25 - shadow * 0.22 + _streaks("wlap_s", 0.12) * (1 - f)
        return h, bright, 1 - shadow * 0.6 - checks * 0.3, 0.8
    if name == "planks":   # weathered deck boards and posts: grey tone per board, open grain, checks, darker gaps
        bx = x * 7 / T
        k = np.floor(bx).astype(int) % 7
        gap = (bx - np.floor(bx)) < 1.5 * 7 / T
        base = lt._aniso("wplk_g", 0.7, 18)
        grain = np.empty((T, T))
        for kk in range(7):
            msk = k == kk
            grain[msk] = np.roll(base, 37 * kk, axis=0)[msk]
        checks = np.clip(-lt._aniso("wplk_k", 0.5, 40) - 2.0, 0, 1)
        joint = ((k == 1) & (np.abs(y - 90) < 1)) | ((k == 4) & (np.abs(y - 205) < 1))
        tone = np.array([0.09, -0.06, 0.02, -0.10, 0.06, -0.03, 0.04])[k]
        h = grain * 0.35 - gap * 2.0 - joint * 1.0 - checks * 0.7
        bright = 1 + tone + grain * 0.08 - gap * 0.5 - joint * 0.15 - checks * 0.3
        return h, bright, 1 - gap * 0.7 - joint * 0.4 - checks * 0.3, 0.8
    if name == "concrete":   # the lift tile plus rust-free water staining down from the top
        h, bright, cav, s = lt._tile("concrete")
        return h, bright + _streaks("wcon_s", 0.08), cav, s
    return lt._tile(name)


WEATHERED = ("paint", "lap", "planks", "concrete")


def image():
    """RGBA float array (SIZE, SIZE, 4), rows bottom-up like Blender images; linear data, not colour."""
    img = np.empty((lt.SIZE, lt.SIZE, 4), np.float32)
    img[...] = 0.5
    for name, i in lt.TILE.items():
        col, row = i % lt.N, i // lt.N
        img[row * T:(row + 1) * T, col * T:(col + 1) * T] = lt._pack(*_tile(name))
    return img
