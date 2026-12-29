# Preview.41 — compact procedural plant carrier streams

Base: preview.40 (`e3cbf9e`). Addresses the plant vertex packing recommendation (SG-19). No new settings, shader modifications, lighting changes, plant geometry changes, topology simplification or visibility/density changes.

## Implementation

New generated procedural plant carriers use one interleaved vertex buffer, preserving POSITION and TEXCOORD5/6/7 semantics. All components are consumed as floats in the existing forward and shadow shaders. The vertex fetch hardware performs normalized fixed-point conversion; no additional shader decode code or texture is needed.

| Attribute | Previous | Packed |
|---|---:|---:|
| Carrier POSITION code | Float32x3, 12 B | Float16x4, 8 B |
| Normalized shape and bloom role | Float32x4, 16 B | SNorm16x4, 8 B |
| Normal | Float32x3, 12 B | SNorm8x4, 4 B |
| Custom colour and ground influence | Float32x4, 16 B | UNorm8x4, 4 B |
| Built-in plant total | 40 B | 20 B |
| Custom plant total | 56 B | 24 B |

Position codes are exact binary fractions. Shape uses signed normalized 16-bit rather than FP16: this is the same byte count, and for the normalized coordinate range it has a smaller absolute quantization error. Preserve the original float streams for unsupported graphics formats, out-of-range attributes, or when quantization would collapse or reverse any nondegenerate template triangle. The source template is checked before duplicating it into carriers. Generated Baked backend geometry keeps its original layout and full precision; existing assets continue to use their old vertex buffers without any migration. Imported source plant assets are untouched.

## Reference quantization

`Checks~/check_plant_carrier_packing.py` evaluates the real bundled `.sgplant` positions, normals, colours and indices, using the same LOD0 normalization and fixed-point rounding as the baker. This is a CPU reference, not a Unity/GPU readback.

- 16 source assets, 42 LODs, 12,193 vertices, 12,960 triangles.
- Maximum normalized shape component error: 0.000015259 (0.001526% of the corresponding plant dimension).
- No valid source triangle collapses or reverses with SNorm16; FP16 shape would collapse/reverse 4.
- Maximum normalized template normal angular error: 0.362 degrees. Undoing the template's original normalization gives a maximum of 0.914 degrees at the authored aspect ratio. Actual instance scaling and deformation can change these errors; this is not a guarantee for arbitrary custom plants or all lighting angles.
- Maximum colour/ground influence component error: 0.001960 (0.196 percentage points). Bundled authored colours are already in working colour space; hardware normalized conversion is linear, not sRGB. This is an absolute bound, not a relative dark-colour bound.

## Estimated memory

Modelled unique custom plant carrier vertex + UInt16 index payload in large uniform surface fields, using the existing field camera windows, default visibility policy, real mixture densities and LOD topology. Shared meshes counted once per template/LOD/slot count. Assumes supported packing on all bundled templates. Excludes ribbon and other noncustom species, textures, materials, serialization and compression. No claim about measured GPU timings or total bundle size.

| Mixture | Old MiB | New MiB |
|---|---:|---:|
| Flowering meadow | 46.970 | 22.866 |
| Roadside verge | 43.757 | 21.364 |
| Woodland floor | 63.569 | 30.715 |
| Wet meadow | 45.358 | 22.204 |
| Blue and white flower bed | 71.069 | 34.543 |
| Ornamental border | 73.133 | 35.609 |

Custom vertex stride is reduced by 57.1%; the combined vertex/index payload decreases by roughly half. No change to vertex invocations or draw counts; bandwidth and actual bundle size savings remain unmeasured. Small fields can allocate less via the existing fixed lattice policy.

## Validation and upgrade

- All 297 offline tests across 37 modules pass. Three new reference tests cover layout, quantization and unique carrier payload.
- Added three Unity EditMode cases: packed stream readback and scene reload on both procedural placement backends, plus rejecting a template whose valid triangle would collapse.
- All shader files unchanged compared with preview.40; no new native shader compilation performed because no shader sources changed. Unity is unavailable, so native vertex fetch, serialized packed layout (including player vertex compression), device compatibility and live appearance remain unverified.
- Rebuild and save the scene to benefit. No rebuild is needed for compatibility. Explicit-root removal remains deferred until wind shelter parity and triangle rendering costs are addressed; lossy field and lightmap compression have not been implemented here.
