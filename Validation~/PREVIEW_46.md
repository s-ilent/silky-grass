# Preview.46 — Size-first fields and bake latency

Baseline: preview.45, `5560d7b`.

## Production priorities

Large-world download size and iteration speed now take precedence over millimetre/degree-perfect grass placement. Keep the original density lattice and LOD distances. On Auto default fields, retain 12.5 cm for compact plots (<=524,288 aligned cells), then begin at 25 cm and double spacing toward 2,097,152 cells up to 2 m. Existing maximum texture extent and 16M sample safety cap still apply, as do explicit benchmark spacing and triangle/legacy feature fallback. A landscape can exceed the target at 2 m; it is not a per-world or bundle budget. On migration, aligned field origins and sampled masks may change root distribution. Centre heights and packed coverage/clump, species IDs, paint values and lightmap address data retain their original encodings at the selected grid resolution.

BC5 decoded gradient error limit is max(0.05 m, 0.2 * field spacing), replacing 0.002 m (0.1 m on 0.5 m cells). BC5 normal pair limit is 15 degrees replacing 2 degrees; no compression of directional lightmap source normals. Varying normals plus varying height/orientation can now use BC7 RGBA with the existing single texture Load and no new keyword, only when no directional atlas is in use. No strict decoded error bound for this BC7 path. Exact constant normal + RG8 shape storage remains. All BC encoders use Fast rather than Best. Same format/size checks, padding and fallbacks remain. Existing shaders and materials remain compatible. Direct lightmap atlas sampling, lighting model and MSAA correction are untouched.

## Estimated raw base texture payload, 600 m square

Aligned field cells: 5,760,000 at 0.25 m; 1,440,000 at 0.5 m. Excludes carrier meshes, masks, mixture lookups, lightmap address textures, original lightmaps, Unity asset headers and bundle compression.

| Mode | Bytes/cell | MiB |
|---|---:|---:|
| Original full at 0.25 m | 16 | 87.89 |
| Preview.45, BC1 with BC5 slopes but full varying attributes at 0.25 m | 9.5 | 52.19 |
| Preview.46, full fallback at 0.5 m | 16 | 21.97 |
| Preview.46, BC5 slopes, BC7 mixed attributes, BC1 colour | 6.5 | 8.93 |
| Preview.46, BC5 slopes, BC7 mixed attributes, BC7 colour | 7 | 9.61 |
| Preview.46, BC5 slopes, directional-preserved RGBA32 attrs, BC1 colour | 9.5 | 13.05 |

## Bake work removed

- Native terrain height/hole/splat data captured during source analysis are reused during field fill, within a 256 MiB temporary snapshot budget; larger or additional sources may be read again. Only the active bake retains the snapshots, released as consumed. Bulk little-endian float writes preserve the previous fingerprint byte order; hole bytes still encode booleans as 0/1. Cache terrain layer tint/scale/offset data and fallback colour instead of calling native properties per sample. Avoid a duplicate interpolated-normal query, or all normal queries if neither normal inheritance nor directional lighting requires one.
- Field raster enumerates only terrain cells whose projected bounds can include a field centre, preserving row-major ordering, holes and shared-edge candidates. Source analysis still evaluates all source triangles for area, slope and bounds. On a 600 m, 4097-sample terrain: old full raster visits 33,554,432 triangles; selected 0.5 m field visits 2,957,312 (91.2% fewer). This is a loop-count model, not an elapsed-time measurement. At lower heightmap resolution the same optimization may save little.
- Cache total density and whether a placement mask is active; avoid no-op mask traversal and clump evaluation for density-zero samples.
- Repeated Light Volumes generation skips unchanged imported shader files (explicit Generate still forces refresh); Unity dependency imports are otherwise managed by Unity. No changes to shader source.
- Generated GrassPatch main asset prefers binary serialization rather than YAML; see Unity 2022.3 `PreferBinarySerialization` (https://docs.unity3d.com/2022.3/Documentation/ScriptReference/PreferBinarySerialization.html). Only affects editor asset persistence, not runtime bundle encoding. Keep initial subasset persistence/verification before marking textures non-readable, but combine that flag's save with the final metadata save. Use targeted save instead of saving unrelated dirty assets. Preserve rollback and old-generation retention until saved scene reference checks. No deletion of data referenced by previous saved scenes.

## Timings and validation

New `Silky Grass bake timing:` logs actual successful field bake phases (setup, source analysis, field setup, raster, packing, carriers, save). `Silky Grass BC ...` logs total/encoder time and accepted/fallback. `Silky Grass field:` reports the existing field payload estimate and `Silky Grass storage:` adds current unique mesh vertex/index payload, editor asset length and retired subasset count. Editor asset size includes any retired generations awaiting safe cleanup. None of these measures uploaded bundle bytes. Use the Console output from the same field before/after and save the scene to remove old generations.

322 offline unittest cases passed, including 1,200 randomized float32 terrain axis comparisons, bulk stream equivalence, size model and updated BC5 reference gates. Added Unity EditMode regression cases for adaptive resolution, filtered terrain traversal and BC7 mixed attribute persistence. Existing binary-persistence and generation tests cover the changed lifecycle contract. Unity itself is not available: no native C# compile, real encoder timing/quality, binary reserialization, actual bake wall time, shader import savings, GPU time or VRChat bundle size measured. No new shader compilation required for the unchanged sources; prior native results are not a new compile. Remaining work: sparse storage and regional allocation, bundle dependency validation and profiling the slowest observed phase.
