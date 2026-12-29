# Preview.40 — field-first storage and shared carriers

Base: preview.39 (`fa61986`). Implements the first two recommendations in the second code review and the build-strip guard. Does not change lighting, specular, masks, material defaults, or authored density and distances.

## Implementation

- Auto now prefers surface fields for compatible ordinary lawns at all candidate counts. Small aligned grids use 0.125 m spacing when at most 524,288 fine samples fit; larger fields retain the default 0.25 m and the existing hardware/sample-budget fallback. An explicit field benchmark keeps its configured resolution. Overlap, field extent, and no occupied field samples fall back to triangles. Baked wind shelter, experimental canopy and non-Camera comparison modes retain the explicit backend; explicit benchmark overrides still work. No code removed from the legacy backend, and existing generated assets still render. Rebuilding from explicit roots changes root positions to the deterministic field lattice, not density.
- For compact fields, choose a fixed field-local lattice for each LOD only when it has no more candidate slots than the moving camera window. Complete 4×4 logical groups preserve XOR permutation, rank, and root identity; no density change. Negative `_FieldWindow.z` selects the fixed mode; positive legacy widths still work.
- Camera/Regional explicit-root, surface-field, and triangle-record carriers share a mesh by geometry family/template, LOD and exact slot count **within a generation**. Store conservative culling bounds in serialized renderer transforms instead of duplicating meshes or setting transient `Renderer.localBounds`. After parenting, conservatively refit world bounds via inverse/forward AABB transforms, including rotated and nonuniformly scaled parents. In unusual sheared hierarchies the refit may overestimate bounds (not undercount). Native pivots and Baked geometry remain unchanged. No cross-patch sharing, to keep ownership/retirement safe.
- Exact Float16x4 POSITION (8 bytes, vs 12) for ribbon procedural carriers when the editor graphics device supports it. Actual baked vertices and full plant attribute streams remain as before. No change to shader vertex decoding. Unity mesh API and actual D3D11 vertex inputs remain untested here.
- Build strip no longer treats every null `BuildReport` as Play Mode. Removes only authoring components during scene builds, preserving generated children. Actual VRChat SDK and AssetBundle dependency exclusion still need validation; the callback test invokes the strip directly, not a full bundle build. On older Unity versions force a fresh bundle build to avoid cached callback results. Save rebuilt scenes to retire old sub-assets normally.

## Reference payload

`Checks~/check_field_first_carriers.py` models the actual lattice and mesh strides, default 512/m², flat fields, one ribbon species, no lightmaps, colour enabled. Raw texture, unique mesh vertex/index bytes only; no material/header overhead, serialization, GPU copies or compression. No Unity build measurements.

| Field | Selected spacing | Base textures | Mesh vertex/index data | Unique carriers / draws | Allocated vertices |
|---|---:|---:|---:|---:|---:|
| 72 × 72 m | 0.125 m | 5.06 MiB | 4.14 MiB | 7 / 63 | 4,006,127 |
| 600 × 600 m | 0.25 m | 87.89 MiB | 4.45 MiB | 8 / 69 | 4,308,263 |

The 72 m field totals ~9.20 MiB in this raw model; the earlier ~100 MiB explicit-root and compressed sizes are separate approximate models, not direct measurements. The higher fine-grid texture cost is deliberate for better edges. Large fields retain the previous texture format. The first row's prior moving-only allocation is 4,308,263 vertices. A 1 m² field now allocates 4,860 vertices versus 4,308,263 for the moving-only field at these distances; explicit-root comparison may be lower. This is allocation, not measured GPU time. Sharing within fields is mostly already present in preview.39; the newly generalized mesh key eliminates bounds-specific duplication in the explicit/triangle paths. No claim of exact explicit-root archive savings without running the Unity scene bake.

## Validation

- All 294 offline tests across 36 modules passed (`PYTHONPATH=Tools:Checks python -m unittest discover -s Checks -p 'check_*.py'`). New offline tests for Auto policy, fixed-lattice coverage/ranks, no increase in field slot capacity, exact half-encoded POSITION, and conservative AABB refit (including sheared parent matrices).
- RGA v13: all 21 field native variants compiled across RDNA 3/3.5/4, no spills or added image loads. Matching gfx1100 variants: base 6022→6078, specular + lightmap 7193→7281, full 8029→8119, basic shadow 4464→4520 weighted nonmemory cost. Matching forward VGPR counts unchanged; static cost is ~1% higher for uniform addressing choice (not a GPU timing).
- Added Unity regression cases for ordinary lawns below old threshold, 12.5 cm resolution, narrow verge fallback, rotated/nonuniform parents, mesh layout and serialization/reload, and null-report component stripping. Kept previous explicit-root test fixtures explicit so they still test the same backend. Unity is unavailable in this environment. Native Unity compilation, Unity culling and build/runtime packing, actual RAM/bundle size, scene visual parity, and VR timings remain unverified.
- Next: pack plant streams with quantified normal/position/colour errors; evaluate field and lightmap compression separately; complete wind shelter parity and triangle workload measurements before removing explicit roots. No arbitrary coarse field spacing or lossy compression was applied in this release.
