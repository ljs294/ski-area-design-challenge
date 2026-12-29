# Regional Ground Flora Pipeline (Western Brush, Eastern Brush & Trail/Glade Grass)

Blender 5.2 LTS procedural + 3D-card-baked asset pipeline for ground-level alpine flora:
- **Western Brush:** `west_juniper` (evergreen alpine juniper), `west_sage_willow` (mountain willow scrub)
- **Eastern Brush:** `east_hobblebush` (broadleaf woodland shrub), `east_alder_berry` (mountain alder/berry scrub)
- **Shared Glade & Trail Grass:** `glade_fern`, `grass_unmowed` (tall bunchgrass for unmowed/natural trails & meadows), `grass_mowed` (short manicured tufts for `TrailMowing.EveryAutumn` runs), `meadow_wildflower`

All models share the same vertex/UV contract as the tree library so `GroundFlora.shader` can drive wind sway,
seasonal colour shifts, snow caps, mowing suppression, and `_SnowLiftMap` snow-depth burial on the GPU:
- **Vertex color `Wind`:** `R` stem sway (`(z/h)^2`), `G` tip flex, `B` per-clump phase, `A` leaf/blade flutter.
- **UV0 `UVMap`:** foliage card UVs (`+U` along shoot/blade, `V = 0.5` spine).
- **UV1 `Data`:** `x` = snow cap capacity (`0..1`), `y` = seasonal drop flag (`1` deciduous/annual, `0` evergreen).
- **UV2 `Season`:** `x` = per-card random (`0..1`), `y` = height fraction (`0..1`).

## Running

```sh
# Pilot set (Gate 1):
blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/build_flora.py -- \
    --out tools/assets/flora/out --pilot 1 --render tools/assets/flora/out/review --grade bluebird

# Full catalog (Phase 3):
blender -b --factory-startup --python-exit-code 1 --python tools/assets/flora/build_flora.py -- \
    --out tools/assets/flora/out --render tools/assets/flora/out/review --grade bluebird
```
