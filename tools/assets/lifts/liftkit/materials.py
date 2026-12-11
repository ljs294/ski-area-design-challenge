"""Blender preview materials that mirror LiftStructure.shader, for the review renders.

Palette swatch (UV2 "Palette") -> albedo, metallic, smoothness; livery tint where Data.y = 1, the accent where it is 2
(LT41); snow where
Data.x > 0 on up-facing surfaces; vertex AO darkens. The FBX only carries the material names; Unity builds
its own materials (LiftImport.cs).
"""
import bpy

SLOTS = ("LiftStructure", "LiftGlass")
GLASS_CLEAR = "LiftGlassClear"   # the third slot (mesh.GLASS_CLEAR), only on assets that use it (owner C17)
CHAIR = "LiftChair"
GLASS_ALPHA = 0.75         # LiftStructure.shader's _GlassAlpha, face-on (LiftGlass)
GLASS_CLEAR_ALPHA = 0.45   # LiftGlassClear's (LiftImport.cs)
SNOW_RGB = (0.93, 0.95, 0.98)
ACCENT_RGB = (0.13, 0.14, 0.15)   # LiftStructure.shader's default _AccentColor (LiftLivery.DarkAccent)


def _sock(sockets, name, kind="RGBA"):
    """A mix node has float, vector and colour sockets under the same name; pick by name and type."""
    return next(s for s in sockets if s.name == name and s.type == kind)


def _nodes(m):
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    return nt


def linear(rgb):
    """sRGB (0-1) to linear, as Unity converts a material colour in a linear-colour project."""
    return tuple(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in rgb)


GRIME_RGB = (0.50, 0.46, 0.40)   # what grime multiplies a colour by at full strength (a warm brown-grey dirt)
GRIME_K = 0.75                    # how far full grime goes toward that
FADE_K = 0.45                     # how far full fade goes toward the colour's own bleached grey
FADE_LIFT = 1.3                   # the bleached grey's brightness against the colour's luminance


def make(name, palette_img, livery_rgb=(0.72, 0.12, 0.09), snow=0.0, glass=False, detail_img=None, glass_alpha=GLASS_ALPHA,
         wear=False, soft_snow=False, look=None):
    """glass_alpha: a glass's face-on opacity (rising to 0.97 at grazing angles, as the shader's _GlassAlpha).
    wear (base art style, AS1): read the AO attribute's R as the occlusion and its G (grime) and B (fade) as wear
    (bldgkit/wear.py); off, the whole attribute colour multiplies in as before. soft_snow (AS5): a world-space noise
    breaks the snow's edge and lets it thin out unevenly. Both off leave the node graph as it always was.
    look (base art style round 2, review renders only): {"grimeK", "fadeK"} how strong full wear is (defaults GRIME_K,
    FADE_K), "spareColour" true keeps wear off saturated (function) swatches, "bevelMm" rounds edges so they catch the
    light, "snowCap" 0-1 lets the snow cover more of a face and read as a thicker cap."""
    look = look or {}
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m["glassAlpha"] = glass_alpha
    nt = _nodes(m)
    N, L = nt.nodes.new, nt.links.new
    out = N("ShaderNodeOutputMaterial")
    bsdf = N("ShaderNodeBsdfPrincipled")
    L(bsdf.outputs["BSDF"], out.inputs["Surface"])

    pal_uv = N("ShaderNodeUVMap")
    pal_uv.uv_map = "Palette"
    tex = N("ShaderNodeTexImage")
    tex.name = "PaletteTex"
    tex.image = palette_img
    tex.interpolation = "Closest"
    L(pal_uv.outputs["UV"], tex.inputs["Vector"])

    data_uv = N("ShaderNodeUVMap")
    data_uv.uv_map = "Data"
    sep = N("ShaderNodeSeparateXYZ")
    L(data_uv.outputs["UV"], sep.inputs["Vector"])

    # alpha -> metallic (A >= 0.5) and smoothness ((A mod 0.5) * 2)
    def math(op, a, b=None, clamp=False):
        n = N("ShaderNodeMath")
        n.operation = op
        n.use_clamp = clamp
        for i, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                n.inputs[i].default_value = x
            else:
                L(x, n.inputs[i])
        return n.outputs[0]

    metallic = math("GREATER_THAN", tex.outputs["Alpha"], 0.499)
    smooth = math("MULTIPLY", math("MODULO", tex.outputs["Alpha"], 0.5), 2.0)
    rough = math("SUBTRACT", 1.0, smooth, clamp=True)

    livery = N("ShaderNodeMix")
    livery.data_type = "RGBA"
    livery.blend_type = "MULTIPLY"
    livery.inputs["B"].default_value = (*linear(livery_rgb), 1.0)
    # the shader's two lerps (LT41): mask 1 takes the livery, 2 the accent; for masks 0-1 the factor is Data.y as before
    to_accent = math("SUBTRACT", sep.outputs["Y"], 1.0, clamp=True)
    # marks above 2 are lenses and windows (3 to 6: they glow in the game, LiftStructure.shader) and keep their swatch
    paint = math("LESS_THAN", sep.outputs["Y"], 2.5)
    L(math("MULTIPLY", math("SUBTRACT", math("MINIMUM", sep.outputs["Y"], 1.0), to_accent), paint), livery.inputs["Factor"])
    base = tex.outputs["Color"]
    cavity = None
    if detail_img is not None:   # detail atlas, sampled like LiftStructure.shader: tile in UV0.x's integer part
        d_uv = N("ShaderNodeUVMap")
        d_uv.uv_map = "UVMap"
        sep_d = N("ShaderNodeSeparateXYZ")
        L(d_uv.outputs["UV"], sep_d.inputs["Vector"])
        tile = math("FLOOR", math("DIVIDE", sep_d.outputs["X"], 256.0))
        lx = math("SUBTRACT", sep_d.outputs["X"], math("MULTIPLY", tile, 256.0))
        du = math("MULTIPLY", math("ADD", math("MODULO", tile, 4.0), math("FRACT", lx)), 0.25)
        dv = math("MULTIPLY", math("ADD", math("FLOOR", math("DIVIDE", tile, 4.0)), math("FRACT", sep_d.outputs["Y"])), 0.25)
        comb = N("ShaderNodeCombineXYZ")
        L(du, comb.inputs["X"])
        L(dv, comb.inputs["Y"])
        dtex = N("ShaderNodeTexImage")
        dtex.name = "DetailTex"
        dtex.image = detail_img
        dtex.interpolation = "Linear"
        L(comb.outputs["Vector"], dtex.inputs["Vector"])
        sep_c = N("ShaderNodeSeparateColor")
        L(dtex.outputs["Color"], sep_c.inputs["Color"])
        bright = math("MULTIPLY", dtex.outputs["Alpha"], 2.0)
        cavity = math("MULTIPLY", sep_c.outputs["Blue"], 2.0, clamp=True)
        lit = N("ShaderNodeMix")
        lit.data_type = "RGBA"
        lit.blend_type = "MULTIPLY"
        lit.inputs["Factor"].default_value = 1.0
        L(base, _sock(lit.inputs, "A"))
        L(bright, _sock(lit.inputs, "B"))
        base = _sock(lit.outputs, "Result")
        ncol = N("ShaderNodeCombineColor")
        L(sep_c.outputs["Red"], ncol.inputs["Red"])
        L(sep_c.outputs["Green"], ncol.inputs["Green"])
        ncol.inputs["Blue"].default_value = 1.0
        nmap = N("ShaderNodeNormalMap")
        nmap.uv_map = "UVMap"
        L(ncol.outputs["Color"], nmap.inputs["Color"])
        normal = nmap.outputs["Normal"]
        if look.get("bevelMm"):   # rounded edges catch the sun (Cycles only; Unity would need a baked edge mask)
            bev = N("ShaderNodeBevel")
            bev.name = "LookBevel"
            bev.samples = 8
            bev.inputs["Radius"].default_value = look["bevelMm"] / 1000.0
            L(normal, bev.inputs["Normal"])
            normal = bev.outputs["Normal"]
        L(normal, bsdf.inputs["Normal"])
    L(base, _sock(livery.inputs, "A"))

    ao = N("ShaderNodeVertexColor")
    ao.layer_name = "AO"
    ao_mix = N("ShaderNodeMix")
    ao_mix.data_type = "RGBA"
    ao_mix.blend_type = "MULTIPLY"
    ao_mix.inputs["Factor"].default_value = 1.0
    accent = N("ShaderNodeMix")
    accent.data_type = "RGBA"
    accent.blend_type = "MULTIPLY"
    L(to_accent, accent.inputs["Factor"])
    L(livery.outputs["Result"], _sock(accent.inputs, "A"))
    ac = N("ShaderNodeRGB")
    ac.name = "Accent"
    ac.outputs[0].default_value = (*linear(ACCENT_RGB), 1.0)
    L(ac.outputs[0], _sock(accent.inputs, "B"))
    coloured = _sock(accent.outputs, "Result")
    ao_rgb = ao.outputs["Color"]
    if wear:
        ch = N("ShaderNodeSeparateColor")
        L(ao.outputs["Color"], ch.inputs["Color"])
        ao_grey = N("ShaderNodeCombineColor")
        for k in ("Red", "Green", "Blue"):
            L(ch.outputs["Red"], ao_grey.inputs[k])
        ao_rgb = ao_grey.outputs["Color"]
        grime_g, fade_b = ch.outputs["Green"], ch.outputs["Blue"]
        if look.get("spareColour"):   # function colours (safety orange, patrol red) stay clean: wear x (1 - 2 x saturation)
            hsv = N("ShaderNodeSeparateColor")
            hsv.mode = "HSV"
            L(coloured, hsv.inputs["Color"])
            keep = math("SUBTRACT", 1.0, math("MULTIPLY", hsv.outputs["Green"], 2.0), clamp=True)
            grime_g, fade_b = math("MULTIPLY", grime_g, keep), math("MULTIPLY", fade_b, keep)
        # fade: toward the colour's own bleached grey
        bw = N("ShaderNodeRGBToBW")
        L(coloured, bw.inputs["Color"])
        grey = N("ShaderNodeCombineColor")
        lifted = math("MINIMUM", math("MULTIPLY", bw.outputs["Val"], FADE_LIFT), 1.0)
        for k in ("Red", "Green", "Blue"):
            L(lifted, grey.inputs[k])
        fade = N("ShaderNodeMix")
        fade.data_type = "RGBA"
        fade.name = "WearFade"
        L(math("MULTIPLY", fade_b, look.get("fadeK", FADE_K)), fade.inputs["Factor"])
        L(coloured, _sock(fade.inputs, "A"))
        L(grey.outputs["Color"], _sock(fade.inputs, "B"))
        # grime: multiply toward the dirt colour
        grime = N("ShaderNodeMix")
        grime.data_type = "RGBA"
        grime.blend_type = "MULTIPLY"
        grime.name = "WearGrime"
        L(math("MULTIPLY", grime_g, look.get("grimeK", GRIME_K)), grime.inputs["Factor"])
        L(_sock(fade.outputs, "Result"), _sock(grime.inputs, "A"))
        _sock(grime.inputs, "B").default_value = (*GRIME_RGB, 1.0)
        coloured = _sock(grime.outputs, "Result")
    L(coloured, ao_mix.inputs["A"])
    if cavity is None:
        L(ao_rgb, ao_mix.inputs["B"])
    else:
        occl = N("ShaderNodeMix")
        occl.data_type = "RGBA"
        occl.blend_type = "MULTIPLY"
        occl.inputs["Factor"].default_value = 1.0
        L(ao_rgb, _sock(occl.inputs, "A"))
        L(cavity, _sock(occl.inputs, "B"))
        L(_sock(occl.outputs, "Result"), _sock(ao_mix.inputs, "B"))

    # snow: capacity x snow load x up-facing (true normal, like the shader's geometric normal)
    geo = N("ShaderNodeNewGeometry")
    sepn = N("ShaderNodeSeparateXYZ")
    L(geo.outputs["Normal"], sepn.inputs["Vector"])   # the shading normal, as LiftStructure.shader (round 4)
    up = N("ShaderNodeMapRange")
    up.inputs["From Min"].default_value = 0.3
    up.inputs["From Max"].default_value = 0.8
    up.interpolation_type = "SMOOTHSTEP"
    L(sepn.outputs["Z"], up.inputs["Value"])
    load = N("ShaderNodeValue")
    load.name = "SnowLoad"
    load.outputs[0].default_value = snow
    snow_amt = math("MULTIPLY", math("MULTIPLY", sep.outputs["X"], load.outputs[0]), up.outputs["Result"], clamp=True)
    if soft_snow:   # break the edge: a world-space noise (about 0.3 m blotches) pushes the amount up or down near it
        co = N("ShaderNodeTexCoord")
        nz = N("ShaderNodeTexNoise")
        nz.inputs["Scale"].default_value = 3.0
        nz.inputs["Detail"].default_value = 4.0
        L(co.outputs["Object"], nz.inputs["Vector"])
        wob = math("MULTIPLY", math("SUBTRACT", nz.outputs["Fac"], 0.5), 1.4)
        soft = N("ShaderNodeMapRange")
        soft.interpolation_type = "SMOOTHSTEP"
        cap = look.get("snowCap", 0.0)   # a thicker-reading cap: the edge moves out and sharpens a little
        soft.inputs["From Min"].default_value = 0.15 - 0.13 * cap
        soft.inputs["From Max"].default_value = 0.55 - 0.30 * cap
        L(math("ADD", snow_amt, wob), soft.inputs["Value"])
        # only where snow could lie at all: faces with no capacity, or facing sideways, stay bare
        snow_amt = math("MULTIPLY", soft.outputs["Result"], math("MINIMUM", math("MULTIPLY", snow_amt, 8.0), 1.0))
    col = N("ShaderNodeMix")
    col.data_type = "RGBA"
    col.inputs["B"].default_value = (*SNOW_RGB, 1.0)
    L(snow_amt, col.inputs["Factor"])
    L(ao_mix.outputs["Result"], col.inputs["A"])
    L(col.outputs["Result"], bsdf.inputs["Base Color"])
    met = N("ShaderNodeMix")
    met.inputs["B"].default_value = 0.0
    L(snow_amt, met.inputs["Factor"])
    L(metallic, met.inputs["A"])
    L(met.outputs["Result"], bsdf.inputs["Metallic"])
    rgh = N("ShaderNodeMix")
    rgh.inputs["B"].default_value = 0.7
    L(snow_amt, rgh.inputs["Factor"])
    L(rough, rgh.inputs["A"])
    L(rgh.outputs["Result"], bsdf.inputs["Roughness"])

    lv = N("ShaderNodeRGB")
    lv.name = "Livery"
    lv.outputs[0].default_value = (*linear(livery_rgb), 1.0)
    L(lv.outputs[0], livery.inputs["B"])
    if glass:   # as LiftStructure.shader: opacity glass_alpha face-on to 0.97 grazing, the mirror reflection kept whole
        lw = N("ShaderNodeLayerWeight")
        lw.inputs["Blend"].default_value = 0.5
        f2 = math("MULTIPLY", lw.outputs["Facing"], lw.outputs["Facing"])
        grazing = math("MULTIPLY", math("MULTIPLY", f2, f2), 0.97 - glass_alpha)
        grazing.node.name = "GlassGrazing"
        face_on = math("ADD", glass_alpha, grazing)
        face_on.node.name = "GlassFaceOn"
        L(face_on, bsdf.inputs["Alpha"])
        bsdf.inputs["Specular IOR Level"].default_value = 0.0
        fres = N("ShaderNodeFresnel")
        fres.inputs["IOR"].default_value = 2.2   # coated station glass: a stronger mirror than plain glass
        gloss = N("ShaderNodeBsdfGlossy")
        gloss.inputs["Roughness"].default_value = 0.04
        mix = N("ShaderNodeMixShader")
        L(fres.outputs["Fac"], mix.inputs["Fac"])
        L(bsdf.outputs["BSDF"], mix.inputs[1])
        L(gloss.outputs["BSDF"], mix.inputs[2])
        L(mix.outputs[0], out.inputs["Surface"])
    nt.nodes.active = tex
    return m


def cull_backfaces(materials):
    """Review renders only: back faces render transparent, as Unity culls them (LiftStructure.shader is Cull Back).
    Cycles shows back faces, which hid single-sided parts and made the glass look opaque (round 3)."""
    for m in materials:
        nt = m.node_tree
        out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
        link = out.inputs["Surface"].links[0] if out.inputs["Surface"].links else None
        if link is None or link.from_node.name == "CullBack":
            continue
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        hole = nt.nodes.new("ShaderNodeBsdfTransparent")
        mix = nt.nodes.new("ShaderNodeMixShader")
        mix.name = "CullBack"
        src = link.from_socket
        nt.links.remove(link)
        nt.links.new(geo.outputs["Backfacing"], mix.inputs["Fac"])
        nt.links.new(src, mix.inputs[1])
        nt.links.new(hole.outputs[0], mix.inputs[2])
        nt.links.new(mix.outputs[0], out.inputs["Surface"])
        m.use_backface_culling = True


def set_snow(materials, snow):
    for m in materials:
        n = m.node_tree.nodes.get("SnowLoad")
        if n:
            n.outputs[0].default_value = snow


def set_livery(materials, rgb):
    for m in materials:
        n = m.node_tree.nodes.get("Livery")
        if n:
            n.outputs[0].default_value = (*linear(rgb), 1.0)


def set_accent(materials, rgb):
    """The accent colour (sRGB), on the parts marked 2 (LT41; the carpet's gallery glass, owner C16)."""
    for m in materials:
        n = m.node_tree.nodes.get("Accent")
        if n:
            n.outputs[0].default_value = (*linear(rgb), 1.0)


def use_palette(materials, img):
    """Points every material's palette texture at img (Workbench previews need an opaque copy: its alpha is
    the packed metallic/smoothness, which Workbench would read as transparency)."""
    for m in materials:
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.name == "PaletteTex":
                n.image = img


def opaque_copy(img, livery=None):
    """An opaque copy of the palette for Workbench previews; livery (an sRGB hex such as "#202326") repaints the livery
    swatch, so review renders show a hood in a player's colour rather than the untinted white."""
    import numpy as np
    from . import palette
    name = img.name + "_opaque"
    out = bpy.data.images.get(name) or bpy.data.images.new(name, img.size[0], img.size[1], alpha=True)
    px = np.empty(img.size[0] * img.size[1] * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px[3::4] = 1.0
    if livery:
        i = palette.INDEX["livery"]
        col, row = i % palette.GRID, i // palette.GRID
        grid = px.reshape(img.size[1], img.size[0], 4)
        c = palette.CELL
        grid[row * c:(row + 1) * c, col * c:(col + 1) * c, :3] = palette.srgb(livery)
        px = grid.ravel()
    out.colorspace_settings.name = "sRGB"
    out.pixels.foreach_set(px)
    return out


def palette_image(pixels, path):
    import numpy as np
    size = pixels.shape[0]
    img = bpy.data.images.get("lift_palette") or bpy.data.images.new("lift_palette", size, size, alpha=True)
    img.colorspace_settings.name = "sRGB"
    img.alpha_mode = "STRAIGHT"
    img.pixels.foreach_set(np.ascontiguousarray(pixels, dtype=np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img


def detail_image(pixels, path, name="lift_trim"):
    """The detail atlas as a non-colour image, saved beside the palette (name: its image datablock; the buildings'
    weathered atlas is bldg_trim)."""
    import numpy as np
    size = pixels.shape[0]
    img = bpy.data.images.get(name) or bpy.data.images.new(name, size, size, alpha=True)
    img.colorspace_settings.name = "Non-Color"
    img.alpha_mode = "STRAIGHT"
    img.pixels.foreach_set(np.ascontiguousarray(pixels, dtype=np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img
