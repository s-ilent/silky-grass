# Triangle placement prototype — preview.16

## Scope

Compare procedural triangle records against the existing surface-field path on identical grass recipes. Both are shader-driven, use prebuilt indexed carriers with native MeshRenderers, and require no runtime scripts. The field shader and original explicit-root shader are byte-identical to preview.15. Normal automatic selection is unchanged for small and ordinary large landscapes. When automatic field rasterization detects overlapping active heights, the baker catches the typed overlap exception and uses triangle records instead. Automatic placement also falls back to triangle records for field extent/coordinate precision errors (not arbitrary bake exceptions). Forced field remains a strict comparison path and rejects overlapping heights. No silent fallback to oversized explicit roots.

The Placement inspector no longer exposes representation or field spacing. Select a Grass System or standalone Grass Patch and use Tools > World Grass > Benchmarks > Placement. The selected override persists in the recipe; Automatic clears it and resets field spacing. Build Grass is still explicit. Output reports the actual representation. No automatic estimate refresh was introduced.

## Data layout

Triangle record (64 bytes, four RGBAFloat texels):

| Texel | XYZ / XY | Remaining values |
|---|---|---|
| 0 | World origin | Candidate count |
| 1 | Edge B-A | Rank phase (0–15) |
| 2 | Edge C-A | Seed low half |
| 3 | Exact integer pairs for normal XY, height/orientation | RG and BA surface colour/AO pairs |

Each attribute pair is a 16-bit integer exactly representable in FP32. No quantization of the position vectors beyond FP32. Barycentric roots lie inside the stored triangle. The native terrain representation is the source heightmap's piecewise planar triangles, not a per-root call to Unity's interpolated-height API.

Per-species, per-capacity buckets have regions of at most 256x256 4-metre centroid tiles. One tile header stores a contiguous work range; each work record stores triangle ID and aligned rank start, with RGFloat where supported (8 bytes) and RGBAFloat otherwise (16 bytes). Capacities are 16, 64 and 256, with a smaller bucket used for tails. Random rank phase prevents systematically retaining one root per tiny triangle at low LOD. LODs enumerate strides 1/4/16 over the same blocks. Identical source order/settings produce stable seeds and positions. Reordering the source or changing subdivision can change the generated distribution.

Camera-relative conservative tile windows cover the requested distance bands plus the triangle edge and camera snap apron. Small regions enumerate all tiles directly if this is cheaper. A region/window uses its peak work count; empty/padded slots are rejected, tile distance is checked before record fetch, and root distance/frustum/clump rejection follows. Record texture payload is independent of root density for a fixed active triangle/profile set, but work-reference payload is not. Region splits, tails, sparse occupancy, and species affect candidate cost. There is no per-root table and no accepted-root cap on triangle generation. GPU texture limits and exact float-index bounds still apply.

## Example theoretical payload

200,000 active triangle/profile records, 925 candidate roots each, without additional subdivision: 200,000 x 64 B plus 800,000 x 8 B = 18.31 MiB. Header atlases, texture row padding, carriers, materials, CPU staging, region layout and actual triangle count are additional. This is not a measured terrain bake. The field example for the 361,196 m² landscape is ~88 MiB with colour and 25 cm spacing; actual bounds determine field bytes. Triangle records can be more expensive than fields on very fine or highly subdivided meshes.

## Limitations / next comparison

- Prototype, not validated in Unity or VRChat. No measured GPU timings, ISA counts, register pressure or actual compile results for the new shader.
- Triangle-centre masks, height scaling, ground colour, normal and orientation are approximate; for active masks/layer filters split to 0.5 m maximum edge, for textured colour/vertex attributes split to 1 m, and otherwise split to 4 m. Narrow masks/exclusions can be missed or extend across the sample triangle. Do not claim exact masking. Procedural root attachment to source mesh triangles is exact apart from FP32 arithmetic. Clump density/height use the world-space noise at each root. Ground orientation is sampled per triangle.
- Native terrain uses source heightmap triangles and holes; colour/layer masks approximate terrain sampling. Extremely high-resolution terrain or heavily masked meshes may produce more records than the field path. Normal automatic mode retains the field for continuous large landscapes.
- Camera-only, no baked wind shelter or experimental distant canopy. Mixed species and custom geometry share the same renderer template, but records are duplicated by active species.
- Work blocks incur padding, and region peak capacity can cause extra work. No assumption that triangle records are faster. Future work: tighter capacity bins, sparse region coverage, mask refinement, compression and shader cost reductions guided by benchmarks.
- Benchmark at least a flat meadow (512/m², 12/24/48 m), rolling continuous terrain, a sparse mesh verge, two stacked surfaces, painted holes, and a ribbon/flower mixture. Use the same recipe/camera path; record bake time, atlas bytes (including headers), carrier count/slots, actual draw calls and GPU time. For stacked surfaces field rejection is an expected correctness result, not a timing comparison. RGA/DXC should compile matched vertex permutations before claiming instruction cost. Verify stereo, mirrors, custom plants, asset cleanup and visibility transitions in Unity.

## Validation

`Checks~/check_triangle_placement.py` implements mathematical references for work allocation, randomized phase and nested rank identities, uniform barycentric sampling, conservative window/tile coverage including negative coordinates, and exact packed attributes. Source checks verify no root list, isolated shader, bake selection and inspector contract. Three new Unity EditMode regression tests cover a forced triangle bake above the old cap, automatic stacked fallback, native terrain holes and mixed geometry. These are unexecuted here. Existing field overlap test updated to expect the typed overlap error; authoring contract explicitly excludes the two hidden placement controls.
