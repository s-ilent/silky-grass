# Preview.48 — Project-wide immutable ribbon carriers

Baseline: preview.47 (`2436091`). No changes to production camera-relative placement, shaders, density, vertex counts, LODs, renderer counts, lightmap, compression or shadows. No runtime scripts or instancing.

## Scope and tradeoffs

Scene-managed field and triangle ribbon carriers above 65,535 vertices now share immutable standalone meshes under `Assets/SilkyGrassGeneratedCarriers/ribbon-v1/`. The versioned key includes exact LOD, slots and FP16x4/FP32x3 encoding; no extra padding, draw merging, material sharing or new per-vertex arithmetic. Cache hits skip allocation and serialization of the large private mesh. Validation checks bounds, topology, layout, full native vertex/index streams and the imported dependency hash; incompatible, dirty or occupied entries fall back to a private mesh. New cache entries are independent of patch transactions; a cancelled bake may leave an unused entry. Cache entries are not replaced in place. Keep the generated carrier assets and .meta files with the project. Small carriers, complex plants, standalone patches and legacy comparison backends stay private to avoid growing the project cache with tiny or arbitrary template-specific assets.

Generation manifests include external mesh references; materials and private meshes remain the ownership identity. Rebuild, remove and discard recovery validate the whole hierarchy. Shared mesh identity alone cannot claim another Grass System. Retirement destroys only verified local sub-assets. Existing **Clean Unused Grass Data** now also offers verified, unreferenced canonical cache entries for explicit trash confirmation. A conservative loaded/project dependency scan and recheck protect other scenes and dirty objects. Entries orphaned by trashing a patch may be eligible on the next cleanup. Moved or modified cache assets are not automatically removed. No automatic project-wide dependency scan during baking.

## Allocation model (FP16 ribbon position streams, default densities and distances)

Eight independent, otherwise identical reference fields, each with its own placement and material data. These are exact modeled carrier byte streams, not Unity resident memory or bundle sizes. Only the shared part of the geometry changes; renderers and allocated slots are unchanged.

| Field size | Private raw carrier streams | Shared raw streams | Renderers before/after |
|---|---:|---:|---:|
| 24 m square ×8 | 112.608 MiB | 17.780 MiB | 48 / 48 |
| 72 m square ×8 | 152.449 MiB | 19.056 MiB | 72 / 72 |
| 600 m square ×8 | 143.419 MiB | 17.927 MiB | 80 / 80 |

Single field: unchanged referenced mesh bytes. Different exact capacities or layouts need different meshes. Mixed unique placements do not share textures or materials. Actual memory residency, build deduplication and saved asset bytes depend on Unity/VRChat; no claim of an eightfold total upload saving. Console storage log now distinguishes shared bytes and cache hits/creations.

## Validation

334 Python unittest cases passed, including the project-carrier allocation model, exact-stream validation source contracts, ownership and cleanup guards. All five generated shadow passes match and shader sources are unchanged from .47, so no new native shader compilation was required. Added a Unity EditMode scenario covering two systems sharing mesh references, separate materials, duplicate hierarchy rejection, discard/recovery, removal and reference-protected cleanup. Unity is unavailable in the current runtime; this case, editor C# compilation, cache serialization, actual baking speed, frame batches, GPU timings and VRChat bundle deduplication remain unverified. No actual GPU or Unity measurement was produced for .48.

Rebuild and save matching Grass Systems to migrate. Existing output remains compatible. The next substantive rendering targets remain compatible species submission consolidation, sparse/disconnected fields and shadow/depth budgeting with real frame-pass measurement.
