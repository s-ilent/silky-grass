# Preview.45 — Guarded BC5 field storage

Baseline: preview.44, `bf855de`.

## Implementation

- Keep the existing exact uniform-slope mode first. For varying slope pairs, stage the two channels over their occupied encoded min/max range, compress as linear BC5_UNORM, and inspect the actual returned compressed blocks. Decode the two unsigned BC4 palettes and their 3-bit indices. Compare against the original encoded 16-bit slopes, not the intermediate 8-bit image. The bound is `(spacing/2) * (abs(dx) + abs(dz) + (rangeX + rangeZ)/255)`, with a one-UNorm8-code allowance for decode differences. Accept only when every occupied cell's bound is <= 2 mm. This bounds additional idealized root-plane reconstruction error over the cell; the previous field approximation and height quantization remain. A field failing this gate stays RGBA16. RG16 retains the original height and coverage/clump words. Range mapping is supplied directly in world slope units; no seed, rank, grid or mask changes.
- Constant encoded normal pairs with varying shape: material normal plus RG8 exact height and orientation, one texture load as before. Fully uniform planar fields retain their existing constant-attribute specialization.
- Variable normal pairs with uniform shape: BC5 attribute texture, exact material height/orientation pair, no additional texture load. Gate uses the octahedral decode's piecewise affine raw vector and a derivative bound to account for any perturbation within the one-code allowance. Accept only within 2 degrees additional angular error. Do not select this path when baked lightmap references are present or inherited normals are disabled. Do not split variable normals and variable shape into two textures merely to save a byte per cell. RGBA32 fallback. No change to direct lightmap sampling or its source-normal reuse decision.
- Compressed images retain original integer coordinates and use existing block-aligned staging, nearest occupied within-block padding, format and payload checks. No lossy compression of heights, packed words, masks, species IDs, or atlas addresses. Original BC1/BC7 colour path retained. Existing materials use the old variants. No new user settings; rebuild and save to apply. Regenerate optional Light Volumes shaders if needed.

BC4/5 palette layout reference: https://learn.microsoft.com/en-us/windows/win32/direct3d10/d3d10-graphics-programming-guide-resources-block-compression . The one-code allowance is an engineering assumption for the CPU model, not a measurement of every GPU's decoder.

## Modelled raw field texture payload

600 x 600 m / 25 cm spacing, 5,760,000 cells, varying colour, excluding paint, mixture and lightmap address textures, original lightmap atlas and carrier meshes. Block alignment exact for this example.

| Layout | Geometry | Attributes | BC1 total MiB | BC7 total MiB |
|---|---:|---:|---:|---:|
| Full preview.44 | 8 B | 4 B | 68.66 | 71.41 |
| Accepted gradient BC5 | 5 B | 4 B | 52.19 | 54.93 |
| Gradient BC5, constant normals | 5 B | 2 B | 41.20 | 43.95 |
| Gradient BC5, accepted normal BC5 | 5 B | 1 B | 35.71 | 38.45 |
| Planar, varying attrs | 4 B | 4 B | 46.69 | 49.44 |
| Planar, constant normals/varying shape | 4 B | 2 B | 35.71 | 38.45 |

Best-case combinations are conditional, not claims about typical terrain. Sharp slope variation can reject the entire gradient image. Nonuniform height/orientation and lightmap references constrain the normal path; constant normals are lossless and may still be used with lightmaps. No bundle compression measurement.

## Validation

317 unittest cases (including six new decoder, randomized root-height bound, normal bound and source checks), standalone precision reference and all five generated shadow pass comparisons passed. Three Unity regression tests added for actual BC5 editor compression/error gates, serialized gradient/height/coverage and exact constant normal RG8. Unity unavailable; these remain unexecuted. CPU reference tests exercise the decoder and bounds, not the Unity codec. Texture creation/serialization, DX11 GPU Load/quality, platform format support, shader variant stripping, additional editor bake time and player timing remain to be tested.

90 actual DXC/SPIR-V and LLPC native vertex compilations succeeded across gfx1100, gfx1151 and gfx1201; no scratch. Compare CSV in `benchmarks/field-bc5/`. RDNA3 static nonmemory weights (not cycles) / image ops / VGPR:

| Mode | Legacy | Compressed / compact |
|---|---|---|
| Basic, BC5 gradients | 6078 / 3 / 42 | 6068 / 4 / 41 |
| Basic, exact constant normal | 6078 / 3 / 42 | 6078 / 3 / 41 |
| Basic, BC5 normals | 6078 / 3 / 42 | 6082 / 3 / 39 |
| Basic, both BC5 | 6078 / 3 / 42 | 6072 / 4 / 39 |
| Specular + affine lightmap, gradient BC5 | 7449 / 5 / 46 | 7439 / 6 / 46 |
| Shadow, gradient BC5 | 4520 / 2 / 30 | 4513 / 3 / 29 |
| Shadow, BC5 normals + constant shape | 4520 / 2 / 30 | 4523 / 1 / 28 |

Compressed gradients increase vertex texture instructions by one, despite slightly lower static arithmetic. The normal-only compact modes do not increase texture operations; shadow can eliminate constant-shape fetch. No actual performance claim. Native benchmark uses simplified Unity headers, no Light Volumes. Old shaders retain their original decode semantics; shading model and screen-space shadow resolve unchanged.
