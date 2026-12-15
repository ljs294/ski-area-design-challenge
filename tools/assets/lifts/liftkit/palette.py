"""Material classes and the shared palette atlas (lift_palette.png, 512 x 512, 16 x 16 swatches of 32 px).

Each face samples one swatch through UV2. RGB is the albedo (sRGB); alpha packs the surface:
metallic = A >= 0.5, smoothness = (A mod 0.5) * 2. Roughness is constant per class and only lift steel is
metallic (roadmap 12). Swatches are flat colour, so the atlas is imported without mips or filtering.
"""
import numpy as np

GRID, CELL = 16, 32
SIZE = GRID * CELL

# name: (sRGB hex, metallic, smoothness). Order is the swatch index; append only, never reorder.
CLASSES = [
    ("galvanised", "#A7ABAE", 1, 0.45),     # structural steel, rails, railings
    ("paint_grey", "#8D949A", 0, 0.40),     # painted terminal steel
    ("paint_dark", "#2E3134", 0, 0.35),     # bullwheel, dark machinery
    ("machined", "#C9CCCF", 1, 0.75),       # axles, pins, cylinder rods
    ("rubber", "#1D1D1E", 0, 0.25),         # sheave liners, bumpers
    ("sheave_red", "#B0281F", 0, 0.45),     # sheave wheels (fixed colour, not livery)
    ("concrete", "#A6A29B", 0, 0.10),       # piers and footings
    ("livery", "#F4F4F2", 0, 0.50),         # hood paint: tinted by the player's colour in the shader
    ("glass", "#1B252D", 0, 0.88),          # tinted hood glass
    ("interior", "#2A2C2E", 0, 0.30),       # machinery seen through the glass
    ("seat_pad", "#161719", 0, 0.28),       # chair bench and backrest padding (black vinyl)
    ("chair_steel", "#AEB4BA", 1, 0.40),    # chair frame, hanger, bar (galvanised)
    ("safety_yellow", "#D6A11E", 0, 0.40),  # ladder rungs, lifting eyes
    ("grating", "#80868B", 1, 0.35),        # deck grating (reads darker than plate)
    ("trim_dark", "#3A3D41", 0, 0.35),      # gutters, frames, rubber seals
    ("white", "#E7E8E8", 0, 0.45),          # hood base band
    ("grip", "#6C7176", 1, 0.55),           # grip body
    ("sheave_rim", "#D9DAD6", 0, 0.45),     # light rims round the red sheave faces (as photographed)
    ("sign_black", "#121315", 0, 0.35),     # tower number plates (black, white number)
    ("aluminium", "#C8CCCF", 1, 0.55),      # snow gun lances, heads and barrels (bare aluminium)
    ("valve_maroon", "#6E2A33", 0, 0.40),   # snow gun valve paddles
    ("spring_blue", "#2A4F9E", 0, 0.45),    # detachable grip springs (as photographed on the D6, owner LM10)
    ("roller_cream", "#E2DCC2", 0, 0.30),   # grip wheels and rollers (cast polyurethane)
    # the Sessellift D6's finishes (lift models 2, round 3 review): the photographed hood is mirror-gloss
    ("livery_gloss", "#F4F4F2", 0, 0.80),   # gloss hood paint, tinted by the livery like `livery`
    ("livery_mirror", "#F4F4F2", 0, 0.90),  # the hood's skirt under the band: reads silver in sun by reflecting snow
    ("white_smooth", "#E7E8E8", 0, 0.55),   # the white underbody, seam-free
    ("roof_alu", "#B4B9BD", 1, 0.50),       # ribbed aluminium roof band
    ("glass_black", "#0A0D10", 0, 0.92),    # mirror-black station glazing
    # the Glidepath carpet's gallery panes (owner C16, 2026-11-05): light glass the lift's accent colour tints (mask 2),
    # so the default dark accent reads as smoked glass and a player's colour as tinted glass
    ("glass_accent", "#F4F4F2", 0, 0.88),
    # the Sessellift G8 cabin's benches (task 4.24, Gate 2): a matte warm light grey, as painted grey in the shaded
    # cabin read navy from the sky's reflection
    ("cabin_grey", "#A9A59D", 0, 0.12),
    # the CSE Super Lynx fan gun's barrel (task 4.33, Gate 2): gloss black paint, as photographed
    ("gloss_black", "#161719", 0, 0.78),
    # the fan gun tower's insulated water hose (task 4.33, build 3): bright blue, as photographed
    ("hose_blue", "#3B82D0", 0, 0.30),
    # the Skogkatt 800 groomer (task 4.33, build 4): the warm charcoal of its hull, deck, blade and tiller, and its
    # cab glazing, drawn opaque (no cab interior). Its red is the livery (mask 1), red until players pick colours
    ("groomer_charcoal", "#2B2927", 0, 0.35),
    ("groomer_glass", "#1A2C40", 0, 0.90),
    ("lens_amber", "#F07A12", 0, 0.85),         # its beacons' amber lenses
    ("lens_red", "#E2231A", 0, 0.85),           # its tail lamps' red lenses
    # its grouser bars: worn track aluminium (owner 2026-12-10: bare `aluminium` read white on the snow at night)
    ("track_alu", "#72777C", 1, 0.35),
]
INDEX = {name: i for i, (name, *_) in enumerate(CLASSES)}


def swatch_uv(name):
    i = INDEX[name]
    col, row = i % GRID, i // GRID
    return ((col + 0.5) / GRID, (row + 0.5) / GRID)


def srgb(hexstr):
    h = hexstr.lstrip("#")
    return tuple(int(h[k:k + 2], 16) / 255.0 for k in (0, 2, 4))


def alpha(metallic, smoothness):
    return 0.5 * metallic + min(smoothness, 0.98) * 0.5


def image():
    """RGBA float array (SIZE, SIZE, 4), rows bottom-up like Blender images; RGB are sRGB values."""
    img = np.zeros((SIZE, SIZE, 4), np.float32)
    img[..., :3] = 0.5
    img[..., 3] = alpha(0, 0.4)
    for name, hexstr, metallic, smooth in CLASSES:
        i = INDEX[name]
        col, row = i % GRID, i // GRID
        img[row * CELL:(row + 1) * CELL, col * CELL:(col + 1) * CELL, :3] = srgb(hexstr)
        img[row * CELL:(row + 1) * CELL, col * CELL:(col + 1) * CELL, 3] = alpha(metallic, smooth)
    return img
