# Preview.50 — Sparse surface-field texture atlases (SG-07, partial)

Baseline: preview.49 (`5525dd2`). Preserve the Camera backend's indexed carriers, consolidated submissions, placement lattice, resolution, density, seed, root IDs, per-species profiles, masks and lighting. No GPU instancing or runtime component. No user settings. Existing bakes still use their original dense variant.

## Storage

After rasterization, when at most half the logical cells are occupied, scan exact low-eight-bit coverage and assign a 1-based tile ID to each occupied 16×16-cell tile. Unoccupied tiles are zero. IDs are stored in a point-sampled R16 UNorm texture; IDs and coverage remain exact. Whole tiles are packed into a power-of-two-column atlas (shift and mask addressing, no per-vertex division), with zero coverage in partial-tile padding. The 16-cell alignment preserves the local 4×4 BC block partition for existing lossy encoders. Pack geometry, attributes, colors, mixture IDs and non-affine lightmap addresses through the same mapping. Constant channels, existing BC compression and mixture-weight specialization still apply. Sparse storage requires R16 support, representable tile IDs and texture dimensions, and at least 50% raw savings on the minimum four-byte geometry payload including the map. Otherwise retain dense storage. Geometry arrays are moved only for sparse layouts; dense candidates retain existing shader path.

Root plane offsets and species-paint addressing stay on the logical grid; fit affine lightmap UVs on that grid before packing. Non-affine lightmap address textures use the packed index; the original atlas textures are still shared. Shader rejects missing tiles before loading geometry and rejects zero-coverage holes within a packed tile as before. Both forward and generated ShadowCaster use the same loader. Compressed values remain lossy as before; no claim of bitwise-identical GPU decompression across independently compressed textures. The `Silky Grass field` log now includes stored cell count and actual payload including tile map.

## Modelled storage

600 × 600 m logical extent, 0.5 m cell spacing (1.44M logical cells), assume 6.5 B/cell for BC5 slopes, RG16 geometry, BC7 attributes and BC1 color. Excludes carriers, mixture weights, paint, lightmap-address data, serialization and bundle compression. These are synthetic examples, not measurements of an actual world; the dense reference compares the same grid and format.

| Planting distribution | Occupied cells | Stored cells | Dense MiB | Sparse MiB |
|---|---:|---:|---:|---:|
| Four 32 m square corner beds | 16,384 | 16,384 | 8.926 | 0.112 |
| Four 128 m square corner fields | 262,144 | 262,144 | 8.926 | 1.636 |
| 8 m perimeter verge | 75,776 | 81,920 | 8.926 | 0.519 |
| Entire field | 1,440,000 | 1,440,000 | 8.926 | 8.926 (dense) |

A 16×16 tile is 8 m wide at the example resolution. Sparse pixel-level noise may occupy too many tiles and remain dense. Dense CPU raster arrays, bounds-based grid resolution, hard extent limits, species-paint rectangle allocation and camera candidate slot counts are unchanged. Empty tiles do not read geometry but the submitted vertices are still present. This pass reduces texture storage, not draw counts or proven GPU time. Next: sparse raster allocation and occupancy-aware dispatch, without regressing submission overhead. Stacked surfaces still use triangle records.

## Native comparison

72 native compilation rows, all successful, 0 scratch; 24 dense candidate rows exactly match preview.49. Sparse static arithmetic +1.99–3.15%, +1 texture operation and 0–1 additional VGPRs. RDNA3 examples:

| Vertex mode | Old → sparse weighted arithmetic | Texture instructions |
|---|---:|---:|
| Basic | 6349 → 6549 | 3 → 4 |
| Specular + atlas reference | 8186 → 8364 | 6 → 7 |
| Gradient + affine lightmap | 7726 → 7904 | 6 → 7 |
| Painted mixture + specular | 8939 → 9119 | 9 → 10 |
| Basic shadow | 4746 → 4877 | 2 → 3 |

See `benchmarks/sparse-field/`. Static counts are not measured cycles. All 344 offline unittest cases pass; all five generated shadow passes match. Offline tests model tile identity, partial tile boundaries, coverage, exact payload mappings and threshold. Added two Unity tests for the actual C# packer and saved island atlas. Unity not available: editor compilation, GPU texture sampling, serialization, real bundle savings, Light Volumes and VR frame timings remain unverified. Rebuild and save to migrate.
