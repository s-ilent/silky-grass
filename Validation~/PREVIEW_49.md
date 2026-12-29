# Preview.49 — Compatible ribbon-species submission consolidation

Baseline: preview.48 (`a178d89`). Retain camera-relative vertex pulling, indexed carrier geometry, existing project-wide carrier sharing, no GPU instancing or runtime component. This is a submission optimization, not a new distribution or geometry model.

## Implementation

Each field's original per-profile LOD ranges are planned before creating renderers. Within a LOD, unpainted ribbon profiles share the same topology and visibility distances; concatenate two original ranges when the balanced carrier allocation removes a draw. Every old logical address, independently authored spacing, seed, mixture share, height/width/bend/wind and root/tip colour is preserved. At most one draw crosses the profile boundary for each accepted pair. The internal `WG_FIELD_PAIR` vertex variant selects the second serialized profile's parameters by slot, subtracts the split, then runs the same FieldRoot loader; forward and generated ShadowCaster reconstruct the same geometry. No new data texture or texture operation. Draws entirely inside one profile retain the original shader path. Complex plants, non-ribbon geometries, species with a baked paint lookup, triangle records and explicit roots are deliberately not merged. Material filters/spatial mixture weights still use each original species index.

The greedy planner requires a strict reduction in draw count. It tracks unique raw ribbon carrier layouts per LOD (actual position and index strides), including ineligible painted ribbon draws. Accepted allocations cannot exceed the previous per-LOD unique payload by more than the greater of 1 MiB or 25%. This is a chosen raw-storage guard, not a bundle estimate or global cache residency guarantee; small equal-density fields can still increase unique mesh bytes. Repeated ranges preserve balanced shared mesh sizes. Only generated material colour controls for paired draws are hidden, since the Species recipe owns the two separate colours. No settings, menus, changes to lighting, compression, density, or shadows. Rebuild and save to apply the consolidation. Old bakes retain their old variant.

## Modelled reference workloads

FP16 position streams, 512 total candidate ribbons/m², uniform mixture, default 12/24/48 m LODs, single system. Raw referenced unique vertex/index streams, not compressed bundle or GPU-resident bytes. Padding differences are at most a few vertices; root count, identities and addresses do not change. Counts exclude additional render passes.

| Field | Species density shares | Renderers before → after | Raw meshes before → after (MiB) |
|---|---|---:|---:|
| 1 m | 50/50 | 6 → 3 | 0.025 → 0.050 |
| 24 m | 80/20 | 9 → 6 | 12.512 → 14.159 |
| 72 m | 60/30/10 | 13 → 10 | 35.655 → 30.227 |
| 600 m | 60/30/10 | 13 → 10 | 39.373 → 33.945 |
| 600 m | 50/50 | 12 → 11 | 15.333 → 16.484 |
| 600 m | 25/25/25/25 | 16 → 16 | 11.860 → 11.860 |
| 600 m | single | 10 → 10 | 17.927 → 17.927 |

The conservative pair planner is not globally optimal and does not consolidate different plant templates or every same-topology mixture. See the reference model in Checks/check_field_species_dispatch.py for all workloads and randomized coverage/eligibility/payload checks.

## Native comparison

All 18 preview.48 non-paired baseline runs have exactly equal CSV metric rows in preview.49, including instruction counts, weighted costs, texture operations and register usage. The additional 18 paired runs pass too (54 total baseline and candidate native runs, gfx1100/gfx1151/gfx1201). Static weighted non-memory arithmetic increases 2.5–5.3% in paired draws only, with unchanged texture operations, zero scratch, register differences −1 to +4 VGPRs. RDNA3 representative costs:

| Vertex mode | Old cost | Paired cost | Texture instructions | VGPR before → paired |
|---|---:|---:|---:|---:|
| Basic | 6349 | 6556 | 3 | 42 → 43 |
| Specular + direct atlas reference | 8186 | 8392 | 6 | 48 → 48 |
| Spatial mixture + specular | 7702 | 7950 | 5 | 47 → 46 |
| BC5 gradient + affine lightmap | 7726 | 7932 | 6 | 46 → 48 |
| Basic shadow | 4746 | 4883 | 2 | 30 → 32 |

The DXC/LLPC harness extracts real shader programs using simplified Unity interface headers. No external Light Volumes dependency, GPU execution, frame submission or Unity player compilation is measured. Results and harness: benchmarks/field-species-dispatch/.

## Validation and limitations

339 offline unittest cases passed, including 600 randomized pair plans with both index budgets and variable eligibility, root-address comparisons, storage caps and non-paired source isolation. All five generated shadow passes match. Added two Unity EditMode cases for the actual C# planner and paired material reload/paint isolation. Unity is unavailable; editor compilation, scene/asset serialization, actual material colour-space behaviour, variant stripping, Light Volumes integration, live VR/GPU timings and build size remain unverified. No claim of actual batch or GPU time reduction. The `Silky Grass species dispatch:` console line prints the actual planned before/after renderer counts and number of paired draws when a merge is accepted.

Next: sparse/disconnected fields and occupancy-aware dispatch; retain SG-12 shadow/depth parity requirements and actual Unity profiling as release gates.
