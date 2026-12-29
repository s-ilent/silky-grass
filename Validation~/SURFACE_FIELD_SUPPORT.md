# Large landscape placement, preview.14

Historical report for preview.14. For current placement selection, mixed species and triangle-record support, see `TRIANGLE_PLACEMENT.md` and the package README.

## Reported failure
361,196.3 square metres, 184,932,489 pre-thinning candidates and 2,821.85 MiB of explicit placement data. The previous per-triangle check rejected based on candidate count before any masks, painted density or clump thinning. Raising the root cap is not a scalable solution.

## Implementation
- Auto chooses the compact field for compatible landscapes above the explicit-root estimate. ExplicitRoots and SurfaceField are selectable. Native Terrain and MeshFilter surfaces share rasterization. The explicit cap now counts accepted roots.
- Single-valued XZ raster of local surface planes: RGBA16 UNorm height/gradients/packed density and clump, RGBA8 normal/height scale/orientation, optional RGBA8 albedo/AO. 12 or 16 bytes per texel; no root lists or world-size camera lookup tables.
- Fixed camera-relative indexed carriers, fourfold nested LOD via a permutation of 4x4 fine-cell coordinates, stable hashes, no scripts. Existing shader files are byte-identical, field has its own shader and optional generated Light Volumes variant. Conservative ring windows omit an always-inside square; each blade tests distance, coverage and view. Field cost is not measured in Unity.
- For a square approximation to the reported area, 0.25 m field spacing, 16 bytes/texel gives 88.18 MiB. At density 512 and LOD distances 12/24/48 m the candidate carrier capacity is 845,313 on flat terrain or 1,302,785 at maximum accepted slope 50 degrees. These are submitted slot capacities, not visible blades or timings. Field samples scale with XZ bounds, not area, so actual memory depends on shape and slope.
- Dense field rectangle maximum 16,777,216 samples and platform texture-size cap, plus a separate 4,000,000 candidate-slot safety cap. Coarsen spacing or separate distant islands for larger extents. Field mask/edge precision is cell-centre sampled; local plane height approximation and global UNorm16 height range have finite error. Overlaps with different active heights detected at a texel fail. Additional species, baked shelter, aggregate canopy and non-Camera render modes still require explicit roots. Auto falls back to explicit for incompatible settings. Preview remains reduced-density explicit scatter.

## Validation
- `Checks~/check_surface_field.py`: five independent CPU reference/source tests (conservative non-overlapping camera windows, stable nested roots for negative and positive coordinates, quantization and coverage packing, reported landscape estimate and isolated shader contracts).
- All 19 prior offline check scripts pass. Existing shader hashes unchanged. One prior textual mask check updated to assert the extracted continuous density function.
- Added five Unity EditMode tests: large landscape plan, auto mesh bake/reload, terrain hole/height, accepted-root budget under painting, stacked-surface rejection. Unity/VRChat and a shader compiler are not installed here; these tests have not been executed. The field shader's actual compilation, rendering and VR performance are not yet verified. Historical XML and benchmark reports are for older releases, not evidence for this path.
