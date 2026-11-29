"""The buildings' palette classes, registered into the lift palette (liftkit/palette.py) from swatch 128 on.

The lift palette fills swatches from 0 and only ever appends; the buildings take the bottom half of the 16 x 16 atlas
(rows 8-15), so the two never collide and one atlas serves both (the lift rows are identical in either). Detail-atlas
tiles per class go into liftkit/textures.CLASS_TILE the same way. Call register() before building anything.

UV1 y (MeshBuilder Style.livery) on buildings: 0 plain, 3 a lamp's lens (emissive at night, by its light's schedule),
4 window glass (glows warm at night, by the building's glow schedule). The lifts use 1 (livery) and 2 (accent).
"""
from liftkit import palette as lift_palette
from liftkit import textures

FIRST = 128
LAMP, WINDOW = 3.0, 4.0

# name: (sRGB hex, metallic, smoothness, detail tile). Order is the swatch index from FIRST; append only.
CLASSES = [
    ("panel_tan", "#E2D5B4", 0, 0.35, "ribbed"),         # insulated metal wall panels (warm cream: T3 scheme A)
    ("roof_charcoal", "#2E6A46", 0, 0.45, "roof_rib"),   # standing-seam roof, forest green (T3 scheme A; metallic stays lift steel only)
    ("trim_bronze", "#F6F4EE", 0, 0.40, "paint"),        # door and window frames, corner and eave trim (white: T3 scheme A)
    ("concrete_base", "#A9A49B", 0, 0.10, "concrete"),   # stem wall, pads, apron, vault lid
    ("transformer_green", "#3F5A46", 0, 0.40, "paint"),  # pad-mount transformers
    ("window_glass", "#121A20", 0, 0.88, "plain"),       # window and door glass (opaque: nothing behind it yet)
    ("lamp_lens", "#F1EDDF", 0, 0.60, "plain"),          # wall-pack lenses
    ("louvre_dark", "#2D3034", 0, 0.30, "paint"),        # louvre blades and the dark behind them
    ("door_panel", "#2B4F3A", 0, 0.38, "panel"),         # roll-up door slats and man-door faces (dark green: T3 scheme A)
    ("fixture_bronze", "#4A3F34", 0, 0.45, "plain"),     # light fixtures: smooth powder-coated cast housings
    ("panel_grey", "#C6C9CA", 0, 0.40, "ribbed"),        # lift huts' ribbed factory panels (light grey, as the terminals)
    ("trim_grey", "#575D62", 0, 0.40, "paint"),          # lift huts' frames, posts and soffit
    ("timber_deck", "#B39572", 0, 0.25, "concrete"),     # unload ramp decking, honey (T3; the tile's board joints)
    ("timber_post", "#8E7457", 0, 0.25, "concrete"),     # unload ramp posts, beams and joists (treated timber, T3)
    ("sign_blue", "#1F4E8C", 0, 0.40, "paint"),          # the UNLOAD HERE board (the game letters it)
    ("door_amber", "#B9832F", 0, 0.42, "panel"),         # the garage's overhead doors, a deep groomer amber (the map's dots)
    ("panel_translucent", "#E4E1D4", 0, 0.50, "ribbed"), # the garage's light band (polycarbonate; glows with the building)
    ("tank_white", "#E2E0D8", 0, 0.40, "paint"),         # the fuel tank, double-wall steel, painted
    # the ski patrol hut (patrolhut.json colours)
    ("siding_brown", "#7A4E30", 0, 0.20, "lap"),         # its walls' lap siding, a warm chestnut stain (AS8 T3; the footprint check's class)
    ("siding_brown_ext", "#7A4E30", 0, 0.20, "lap"),     # the same siding off the enclosed walls (pediment, lean-to)
    ("roof_red", "#C8342A", 0, 0.40, "paint"),           # ribbed metal roofing, a strong red: identity from above (AS8) (ribs are geometry)
    ("trim_white", "#F6F4EE", 0, 0.30, "paint"),         # casings, sashes, corner boards, the ridge cap: a bright white
    ("fascia_brown", "#553826", 0, 0.25, "paint"),       # fascia and rake boards
    ("skirt_brown", "#553826", 0, 0.20, "planks"),       # the skirt boards round the crawl space (vertical)
    ("sign_brown", "#2F2219", 0, 0.35, "paint"),         # sign boards
    ("ski_red", "#C23B2E", 0, 0.50, "paint"),            # the emblem's skis, the badge, skis in the rack
    ("toboggan_orange", "#D9532B", 0, 0.60, "gloss"),    # rescue toboggans' fibreglass tubs
    ("tarp_navy", "#22304A", 0, 0.20, "seat"),           # the toboggans' covers
    ("curtain_linen", "#D9CBAA", 0, 0.10, "seat"),       # curtains behind the glass (glass slot; mask 4.5)
    ("stove_black", "#232323", 0, 0.30, "paint"),        # the wood-stove style chimney, its cap and collar
    ("lantern_black", "#1C1C1C", 0, 0.40, "paint"),      # the porch lantern and the deck's barn shades
    ("porch_ceiling", "#A88E6C", 0, 0.25, "planks"),     # the porch's tongue-and-groove ceiling, clear-finished
    # the base art style (art-style-base.md): the patrol hut's open timber and its safety-orange gear
    ("deck_weathered", "#B39572", 0, 0.18, "planks"),    # deck, stair and table boards, warm honey wood (AS8; the name is round 1's)
    ("post_weathered", "#8E7457", 0, 0.18, "planks"),    # posts, rails, rims and stringers, a darker warm wood
    ("safety_orange", "#E2461C", 0, 0.40, "paint"),      # closure poles and the fence roll
]

CURTAIN = 4.5   # UV1 y of curtains: a window that glows dimmer, tinted by its fabric (render_photos; the game reads it
                # as a window, > 3.5, until phase 6 teaches the shader the difference)


def register(overrides=None):
    """overrides: {class: sRGB hex} for a review variant's build (build_buildings --variant); never the game's."""
    if "panel_tan" in lift_palette.INDEX:
        return
    overrides = overrides or {}
    unknown = set(overrides) - {c[0] for c in CLASSES}
    if unknown:
        raise SystemExit(f"palette overrides name no building class: {', '.join(sorted(unknown))}")
    for k, (name, hexstr, metallic, smooth, tile) in enumerate(CLASSES):
        lift_palette.CLASSES.append((name, overrides.get(name, hexstr), metallic, smooth))
        lift_palette.INDEX[name] = FIRST + k
        textures.CLASS_TILE[name] = tile
