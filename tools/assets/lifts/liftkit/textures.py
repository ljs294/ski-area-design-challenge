"""The detail atlas lift_trim.png: 4 x 4 tiles of 256 px, each tile one metre of surface (3.9 mm per px).

Channels, as LiftStructure.shader reads them (0.5 is neutral everywhere): RG tangent-space normal, B cavity
(multiplies occlusion by 2B), A brightness (multiplies albedo by 2A). Every pattern is periodic over its tile
(FFT-filtered noise, integer-pitch bars and seams), so a tile repeats without seams. Deterministic: fixed seeds.

Faces pick a tile by palette class (CLASS_TILE) or by Style.trim, and get box-mapped UV0 in metres; see
mesh.detail_uv for the encoding.
"""
import zlib

import numpy as np

N, T = 4, 256
SIZE = N * T
TILES = ["plain", "paint", "galvanised", "grating", "checker", "concrete", "panel", "rubber", "seat", "gloss", "roof_rib",
         "belt", "ribbed", "planks", "lap"]   # append only: a tile keeps its slot
TILE = {name: i for i, name in enumerate(TILES)}
CLASS_TILE = {
    "galvanised": "galvanised", "paint_grey": "paint", "paint_dark": "paint", "machined": "plain",
    "rubber": "rubber", "sheave_red": "paint", "concrete": "concrete", "livery": "panel", "glass": "plain",
    "interior": "plain", "seat_pad": "seat", "chair_steel": "galvanised", "safety_yellow": "paint",
    "grating": "grating", "trim_dark": "paint", "white": "panel", "grip": "galvanised", "sheave_rim": "paint",
    "sign_black": "paint", "aluminium": "plain", "valve_maroon": "paint",
    # the D6's gloss panels carry no seam grid: their joints are geometry on the real panel lines
    "livery_gloss": "gloss", "livery_mirror": "gloss", "white_smooth": "gloss", "roof_alu": "roof_rib",
    "glass_black": "plain", "cabin_grey": "paint", "hose_blue": "rubber",
}


def tile_of(style):
    return TILE[style.trim or CLASS_TILE.get(style.cls, "plain")]


def _noise(name, sigma):
    """Periodic Gaussian-filtered white noise over one tile, zero mean, unit deviation."""
    rng = np.random.default_rng(zlib.crc32(name.encode()))
    white = rng.standard_normal((T, T))
    f = np.fft.fftfreq(T)
    fx, fy = np.meshgrid(f, f)
    kernel = np.exp(-2 * (np.pi * sigma) ** 2 * (fx ** 2 + fy ** 2))
    out = np.real(np.fft.ifft2(np.fft.fft2(white) * kernel))
    return (out - out.mean()) / (out.std() + 1e-9)


def _aniso(name, sx, sy):
    """Periodic noise like _noise, filtered sx px across x and sy px along y (a grain running along y)."""
    rng = np.random.default_rng(zlib.crc32(name.encode()))
    white = rng.standard_normal((T, T))
    f = np.fft.fftfreq(T)
    fx, fy = np.meshgrid(f, f)
    kernel = np.exp(-2 * np.pi ** 2 * ((sx * fx) ** 2 + (sy * fy) ** 2))
    out = np.real(np.fft.ifft2(np.fft.fft2(white) * kernel))
    return (out - out.mean()) / (out.std() + 1e-9)


def _grid():
    y, x = np.mgrid[0:T, 0:T]
    return x.astype(np.float64), y.astype(np.float64)


def _tile(name):
    """(height in px units, brightness multiplier, cavity multiplier, normal strength) for one tile."""
    x, y = _grid()
    ones = np.ones((T, T))
    if name == "plain":
        return np.zeros((T, T)), ones, ones, 0.0
    if name == "paint":   # orange peel and faint mottling
        return _noise("paint_h", 1.6) * 0.35, 1 + _noise("paint_b", 24) * 0.025, ones, 0.6
    if name == "galvanised":   # spangle patches and a fine grain
        sp = np.tanh(_noise("galv_s", 7) * 1.8)
        return _noise("galv_h", 1.5) * 0.1, 1 + sp * 0.05 + _noise("galv_f", 1.2) * 0.015, ones, 0.3
    if name == "grating":   # bearing bars every 8 px (31 mm) along x, cross bars every 32 px (125 mm)
        bar = (x % 8) < 2
        cross = (y % 32) < 2
        solid = bar | cross
        h = np.where(solid, 1.0, -1.2)
        return h * 1.2, np.where(solid, 1.08, 0.35), np.where(solid, 1.0, 0.4), 1.0
    if name == "checker":   # raised lugs on a 16 px (62 mm) grid, alternating direction
        cx, cy = (x % 16) - 7.5, (y % 16) - 7.5
        alt = ((x // 16 + y // 16) % 2) * 2 - 1
        u, v = (cx + alt * cy) / 1.414, (cx - alt * cy) / 1.414
        lug = np.clip(1 - (np.abs(u) / 6.5) ** 2 - (np.abs(v) / 1.6) ** 2, 0, 1)
        return lug * 2.0 + _noise("chk_h", 1) * 0.1, 1 + lug * 0.06, 1 - (1 - lug) * 0.1, 0.9
    if name == "concrete":   # form boards 64 px (0.25 m) high with their joints, pores, board-to-board tone
        joint = (y % 64) < 1.5
        board = (y // 64).astype(int)
        tone = np.array([0.03, -0.02, 0.01, -0.03])[board % 4]
        pores = np.clip(-_noise("con_p", 0.8) - 2.2, 0, 1)
        h = _noise("con_h", 3) * 0.3 - joint * 1.0 - pores * 0.8
        return h, 1 + tone + _noise("con_b", 18) * 0.03 - joint * 0.12, 1 - joint * 0.35 - pores * 0.3, 0.7
    if name == "panel":   # smooth painted panels with a seam at each metre
        seam = (x < 1.5) | (y < 1.5)
        return _noise("pan_h", 2.0) * 0.12 - seam * 1.5, 1 - seam * 0.1, 1 - seam * 0.4, 0.8
    if name == "rubber":
        return _noise("rub_h", 0.8) * 0.2, 1 + _noise("rub_b", 6) * 0.03, ones, 0.4
    if name == "seat":   # padded vinyl: a fine grain over soft, broad undulation
        return _noise("seat_h", 0.7) * 0.06 + _noise("seat_w", 10) * 0.8, 1 + _noise("seat_b", 12) * 0.02, ones, 0.25
    if name == "gloss":   # gloss panels: no seams, only a faint long-wave ripple in the reflections
        return _noise("glo_h", 24) * 0.4, 1 + _noise("glo_b", 30) * 0.01, ones, 0.05
    if name == "roof_rib":   # standing ribs every 128 px (0.5 m) across x, 10 px wide, rounded
        d = np.minimum(x % 128, 128 - x % 128)
        rib = np.clip(1 - (d / 5.0) ** 2, 0, 1)
        return rib * 3.0 + _noise("rib_h", 1.5) * 0.08, 1 + rib * 0.06, 1 - (d < 8) * (1 - rib) * 0.3, 0.9
    if name == "belt":   # a carpet's belt: round perforations every 8 px (31 mm), raised studs every 32 px (0.125 m)
        hx, hy = (x % 8) - 3.5, (y % 8) - 3.5
        hole = np.clip(1 - (hx ** 2 + hy ** 2) / 2.6, 0, 1)
        sx, sy = ((x + 16) % 32) - 15.5, ((y + 16) % 32) - 15.5
        stud = np.clip(1 - (sx ** 2 + sy ** 2) / 14.0, 0, 1)
        h = stud * 2.0 - hole * 1.5 + _noise("belt_h", 0.8) * 0.1
        return h, 1 + stud * 0.6 - hole * 0.55, 1 - hole * 0.5, 0.8
    if name == "ribbed":   # a carpet's deck plates: fine round ribs every 4 px (16 mm) along x (the carpet's u)
        d = (y % 4) - 1.5
        rib = np.clip(1 - (d / 1.6) ** 2, 0, 1)
        return rib * 1.0 + _noise("ribd_h", 1.5) * 0.06, 1 + rib * 0.06 + _noise("ribd_b", 20) * 0.02, 1 - (1 - rib) * 0.25, 0.8
    if name == "planks":   # timber deck boards running along y, 7 a metre (143 mm) across x with 6 mm gaps between them,
        #                      grain along each board (shifted board to board), a tone per board, two butt joints a metre
        bx = x * 7 / T
        k = np.floor(bx).astype(int) % 7
        gap = (bx - np.floor(bx)) < 1.5 * 7 / T
        base = _aniso("plk_g", 0.7, 18)
        grain = np.empty((T, T))
        for kk in range(7):
            m = k == kk
            grain[m] = np.roll(base, 37 * kk, axis=0)[m]
        joint = ((k == 1) & (np.abs(y - 90) < 1)) | ((k == 4) & (np.abs(y - 205) < 1))
        tone = np.array([0.04, -0.03, 0.01, -0.05, 0.03, -0.01, 0.02])[k]
        h = grain * 0.25 - gap * 2.0 - joint * 1.0
        bright = 1 + tone + grain * 0.05 - gap * 0.4 - joint * 0.15
        return h, bright, 1 - gap * 0.6 - joint * 0.4, 0.7
    if name == "lap":   # bevelled lap siding (the patrol hut): 7 courses a metre (143 mm) up y, each thickest at its
        #                 butt and thinning upward, a shadow line under each butt, grain along x, a tone per course
        by = y * 7 / T
        k = np.floor(by).astype(int) % 7
        f = by - np.floor(by)                      # 0 at a course's butt (its bottom edge), 1 at its top
        shadow = f > 0.90                          # the strip just under the next course's butt
        grain = _aniso("lap_g", 22, 0.8)
        tone = np.array([0.03, -0.02, 0.01, -0.04, 0.02, -0.01, 0.03])[k]
        h = -f * 2.2 + grain * 0.12
        bright = 1 + tone + grain * 0.04 - shadow * 0.18
        return h, bright, 1 - shadow * 0.55, 0.8
    raise KeyError(name)


def _pack(h, bright, cavity, strength):
    """Tile channels as RGBA floats (T, T, 4); normals from periodic central differences."""
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    n = np.stack([-dx, -dy, np.ones_like(h)], axis=-1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    rgba = np.empty((T, T, 4))
    rgba[..., 0] = n[..., 0] * 0.5 + 0.5
    rgba[..., 1] = n[..., 1] * 0.5 + 0.5
    rgba[..., 2] = np.clip(cavity, 0, 2) * 0.5
    rgba[..., 3] = np.clip(bright, 0, 2) * 0.5
    return rgba


def image():
    """RGBA float array (SIZE, SIZE, 4), rows bottom-up like Blender images; linear data, not colour."""
    img = np.empty((SIZE, SIZE, 4), np.float32)
    img[...] = 0.5
    for name, i in TILE.items():
        col, row = i % N, i // N
        img[row * T:(row + 1) * T, col * T:(col + 1) * T] = _pack(*_tile(name))
    return img
