# Preview.39 — review fixes

Base: preview.38 (`e496b54`). No change to its specular, baked illumination, MSAA receiver correction, or shading defaults. No new user-facing settings or menus.

| Commit | Change |
|---|---|
| a40f5b4 | Preserve authored ground-colour influence when inheritance is disabled. An intentional zero remains valid. Older recipes already saved with zero need manual correction if unintended. |
| 2885149 | Evaluate multiple triangle work-block decompositions and conservative camera windows using actual carrier allocation, draw counts and header/work texels. Preserve root identity and existing shader block format. Reject higher grass draw counts; allow up to two extra draws for complex plants only with at least 50% vertex savings. Limit header/work texels to twice baseline. |
| 29233de | Vertical visibility fade and early rejection at the far distance. Horizontal LOD rings remain unchanged. Does not lower submitted carrier vertex counts; avoids subsequent work on vertically distant roots. Shadow and depth geometry use the same visibility. |
| f7c5da4 | Clear serialized readability on newly saved generated textures, after asset persistence, with warning/fallback if the property is unavailable. Leave meshes and source textures alone. GPU readback for editor diagnostics where needed. |
| 0d36675 | Seed build analysis from the successful bake; distinguish committed build status from stale estimates. Keep source verification manual, with no new automatic scan. |
| 953b08e | Match built-in terrain control texture sampling at texel centres (`uv*(size-1)` in index space). Warn once for lightmapped meshes lacking UV2, without guessing UV0. |

## Triangle allocation reference

Independent Python model, flat 256 x 256 m, 512 candidates/m², default 12/24/48 m LOD distances, cyclic equal root counts. Before culling; not measured GPU timings or a reproduction of a particular production scene.

| Roots per triangle | Baseline vertices | Selected vertices | Draws before/after | Header/work texels before/after |
|---:|---:|---:|---:|---:|
|32|21,653,376|13,394,624|336/258|1,122,304/2,039,808|
|64|13,795,296|13,795,296|216/216|1,024,000/1,024,000|
|128|21,653,376|10,188,464|336/215|286,720/516,096|
|256|11,830,776|11,830,776|186/186|262,144/262,144|
|512|11,503,356|11,503,356|182/182|200,704/200,704|

The additional metadata is a deliberate bounded tradeoff. Tile size remains 4 m; this is not triangle/field performance parity. Bake-time overhead and hardware timing remain unmeasured.

## Validation

- 289 tests across 35 offline check modules passed (`python -m unittest discover -s Checks -p 'check_*.py'`), including generated shadow parity and new allocation reference tests.
- 66 native vertex compilations passed (22 programs, RDNA 3/3.5/4, no scratch spills). On gfx1100 base paths: roots 5575→5751, fields 5759→6022, triangles 7152→7407 weighted nonmemory cost; vertical visibility adds arithmetic but no new texture reads. Cost is static, not frame time. See `benchmarks/review-fixes/`.
- Added Unity regression cases for inheritance, allocator, generated texture reload and build analysis. Unity unavailable here: C# compilation, real EditMode suite, serialized readability and player RAM impact, bake-time cost, hardware and VR performance remain unverified. Existing generated textures are not modified automatically; rebuild to apply storage, terrain and allocation fixes. Refresh optional generated Light Volumes shaders if used.
- Interaction sample height handling, bright-root artifact, and further sparse allocation remain deferred.
