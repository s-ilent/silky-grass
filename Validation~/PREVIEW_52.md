# Preview.52 — Sparse CPU raster staging (SG-07, partial)

Baseline: preview.51 (`f7c8aee`). This is an editor-only storage optimization. Shader source, placement lattice, field spacing, rendered density, GPU sparse atlas policy, draw dispatch and compression formats are unchanged. No new settings, runtime components or Unity instancing.

## Implementation

The previous raster allocated full-grid geometry, attributes, optional colour and mixture arrays, plus a full-grid lightmap address array on the first valid address. It later scanned the dense grid and copied the occupied cells into the sparse atlas. Sparse candidate fields now allocate 16×16 sample payload tiles only on the first accepted sample (nonzero quantized density). Lightmap addresses are lazy per tile. A small tile-reference directory covers the logical grid. Likely contiguous unmasked fields and grids below 65,536 cells use the direct dense writer; the coverage estimate only affects CPU staging, never the final texture policy. If tile count alone proves that even ideal atlas packing cannot save half the minimum geometry payload, promote once to dense storage, copying every occupied tile and releasing references as they are copied. Unsupported or uneconomical final sparse layouts also use dense output.

Preserve the old atlas IDs by sorting by each tile's first occupied logical cell, not source traversal or tile-row order. All payloads are copied together, including partial tiles, attributes, colour, mixtures and lightmap addresses. Keep the original logical cell as the key for species painting and preserve the existing overlapping-surface rejection and first-writer rule. Fit lightmap mappings on packed payloads using inverse logical indices, with original row-major first point and far/third-point tie breaking. Verify every occupied cell with the original tolerance, atlas identity and normal checks. No duplicate lightmap illumination.

The bake log `Silky Grass raster staging:` reports allocated raster cells and managed sample-array payload immediately before packing, excluding array/object overhead, temporary atlas buffers, texture compression, source snapshots, paint dictionaries and GC. Existing stage timings remain available. This is not a peak RAM or end-to-end bake-time measurement.

## Reference model

600 m square logical extent, 0.5 m field spacing, 1,440,000 cells. Single species with varying surface colour and no lightmap addresses, 16 bytes per cell of raw CPU staging data. The beds are aligned to 16-cell tile boundaries.

| Arrangement | Old staged cells | New staged cells | Old payload (MiB) | New payload (MiB) |
|---|---:|---:|---:|---:|
| Four 8 m beds | 1,440,000 | 1,024 | 21.973 | 0.016 |
| Four 32 m beds | 1,440,000 | 16,384 | 21.973 | 0.250 |
| Four 128 m fields | 1,440,000 | 262,144 | 21.973 | 4.000 |
| Contiguous unmasked field | 1,440,000 | 1,440,000 | 21.973 | 21.973 |

If all occupied tiles carry valid lightmap addresses, add 16 bytes per allocated cell. Prior full-grid lightmap address staging adds 21.973 MiB in this reference. The final packed atlas and texture formats are unchanged, so this is an editor-memory and packing-work improvement, not another bundle-size reduction. Dense promotion may temporarily hold both the dense buffer and occupied tiles, though the latter references are released during copying. Actual managed peak and GC depend on Unity/Mono.

## Validation

The complete offline unittest log records 355 tests passed across 47 modules (including six new sparse raster model and source-contract cases). Randomized out-of-order sampling, first-writer payload parity, partial tiles, dense promotion and fallback, lightmap point selection/tie breaking and allocation models checked. Added three Unity EditMode regression tests for actual managed staging/packing, dense promotion/fallback and logical affine fit. Unity and a C# compiler are unavailable in this environment; the EditMode tests have not run. Shader files unchanged, so no new DXC run. Five generated shadow parity checks included in the offline suite. No measured Unity bake-time, GC or peak memory results.

Remaining: skip expensive colour/normal work for samples rejected by masks, reduce source-triangle traversal and analysis overhead where possible, sparse per-species paint rectangles, multi-ribbon sparse dispatch, finer logical extent planning and real-scene qualification.
