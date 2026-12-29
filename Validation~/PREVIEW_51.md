# Preview.51 — Occupancy-aware surface-field dispatch (SG-07, partial)

Baseline: preview.50 (`de5582d`). The static script-free Camera renderer remains the production design. No conventional GPU instancing, additional renderer groups, runtime components, settings, lighting changes or density changes. Existing materials retain their old variants. Rebuild and save to migrate.

## Placement and planning

Sparse texture storage supplies the occupied 16-cell tile map. For each species/LOD, evaluate two power-of-two lattice block sizes (approximately 2–8 m, depending on density) and fixed global lists or 4/8 m camera bins. Work blocks are non-overlapping and aligned to the fine lattice's 4×4 XOR permutation; each logical root is addressed once. For a camera bin, conservative rectangle-to-rectangle near/far ring tests include all blocks that can intersect the original visibility annulus for any camera in that bin, with a rounding margin. The original per-root ring, field coverage, species masks, view and vertical culling remain authoritative. Camera-bin lists deduplicate identical neighborhoods. A block outside coverage can still submit vertices that are rejected in the original shader. The optional WG_FIELD_WORK vertex variant uses one exact R32_UINT texture; records pack two 16-bit coordinates, headers pack a 17-bit record offset and 15-bit count. No lossy encoding. The fixed list needs one extra fetch, camera-bin list two. Native static counts include both branches.

Accept only at least 25% fewer candidate slots for a selected LOD; cap table storage at 512 KiB/LOD and 2 MiB/system and planner traversal at 1M visits per candidate stage. Unsupported formats, precision/coordinate limits, large dense local neighborhoods or over-budget cases fall back to the existing dispatch. Multiple ribbon species retain their previous pairing planner; non-ribbon profiles may use independent sparse work lists. For a single ribbon, reject the combined plan if the referenced raw unique mesh + lookup payload over all its LODs increases. This is not a whole-project cache or compressed bundle cost model. No extra renderers are created for tiles or camera bins. Dense CPU raster allocation and field resolution policy unchanged.

## Reference model

600 m logical square, 0.5 m grid, 512 blades/m², 12/24/48 m LOD distances. Single ribbon species, 524288-vertex carrier limit, FP16x4 carrier position. Figures include balanced carrier padding in submitted vertex counts. Work tables are extra exact data textures; original placement textures unchanged from preview.50.

| Distribution | Previous → new submitted vertices/pass | Renderers | Added work MiB |
|---|---:|---:|---:|
| Four 8 m beds | 4,308,273 → 552,960 | 10 → 3 | 0.338 |
| Four 32 m beds | 4,308,273 → 3,035,535 | 10 → 8 | 0.798 |
| 8 m straight verge | 4,308,273 → 1,794,823 | 10 → 5 | 0.880 |
| Four 128 m fields | unchanged | 10 → 10 | 0 |
| 8 m perimeter verge | unchanged (raw payload guard) | 10 → 10 | 0 |

Four 8 m beds: raw unique carrier streams plus work table approximately 17.93 → 8.89 MiB; four 32 m beds 17.93 → 14.52 MiB; straight verge 17.93 → 14.93 MiB. These are modelled, not compressed bundle sizes or GPU timings. A field with sparse storage may still have a dense local camera neighborhood, hence the fallback. See Checks/check_sparse_dispatch.py and benchmarks/sparse-dispatch/allocation.txt.

## Validation

Native DXC + LLPC harness: 69 successful compilations across RDNA3/3.5/4; 48 existing dense/sparse rows match preview.50 metrics exactly. Work variant +0.28–2.14% nonmemory weighted arithmetic, +2 static texture instructions, unchanged VGPR counts and zero scratch in the tested modes. Shader stubs are not Unity; external Light Volumes, Unity integer texture serialization/sampling, actual GPU cost and bundle deduplication remain unverified. All five generated shadow passes match. All 349 offline unittest cases across 46 modules passed (separate module runs; initial test runner import failure resolved by setting PYTHONPATH=Checks:Tools). Final payload guard and documentation changes received 24 focused reruns. Added an actual C# planner coverage test and extended the sparse-atlas Unity serialization regression; Unity execution remains unavailable. No actual bake-latency measurement; the planner adds bounded editor work. Remaining SG-07: dense CPU raster arrays, paint storage, multi-ribbon sparse dispatch, more compact camera work metadata and real scene qualification.
