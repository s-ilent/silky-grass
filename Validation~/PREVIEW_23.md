# Preview.23 — geometry-aware species visibility

Baseline: preview.22 (`f7385b3`). Removes the specular comparison menu. Shader source is unchanged.

## Implementation

For non-grass families, the baker uses the largest vertex count across the three authored LOD meshes. Distance scale = clamp(sqrt(32 / peakVertices), 0.25, 1). Ribbon, folded blade and tuft keep full distances. All three ring distances scale together; plant densities, placement, meshes, masks and rank strides remain unchanged. The minimum distance scale prevents high-detail custom meshes from disappearing at extremely short distances. This is an automatic heuristic, not an absolute or measured GPU vertex budget.

Surface-field and triangle-record camera windows use the same effective distances as their generated materials. Explicit-root Camera/Regional use the corresponding family/template distances when building camera lookup grids. Native and Baked use the shorter shader visibility, but still submit their original static geometry. Forward and ShadowCaster/depth use identical material distances. Field allocation checks the actual sum of species windows rather than the hypothetical single full-density lattice.

## CPU allocation comparison

Using the exact field-window formula, flat terrain, uniform planting at recipe densities, 12/24/48 m global distances, actual bundled mesh vertex counts and no masks. Counts include padded candidate vertices but not draw culling or shadows. No GPU timing is implied.

| Mixture | Original vertices | New vertices | Reduction |
|---|---:|---:|---:|
| Flowering meadow | 9,633,374 | 3,771,334 | 60.9% |
| Roadside verge | 7,618,132 | 3,072,875 | 59.7% |
| Woodland floor | 14,549,550 | 2,891,799 | 80.1% |
| Wet meadow | 11,672,475 | 2,878,264 | 75.3% |
| Blue and white flower bed | 32,535,409 | 4,311,515 | 86.7% |
| Ornamental border | 21,197,762 | 3,167,963 | 85.1% |

Rebuild existing systems to apply. Selected species report their three actual distances. Check whether flower disappearance at distance is acceptable; the near geometry itself is unchanged. If unacceptable, prioritize inexpensive far bloom proxies rather than undoing the work reduction. Profile both backends on the same camera path, including depth and shadow passes. Triangle peak padding and shadow-specific geometry remain open. Distant texture handoff remains deferred. Unity and VR execution unavailable here.

All 31 offline checks passed. Three parameterized EditMode bake cases were added to verify matching material distances in each placement representation; these are not executed here.
