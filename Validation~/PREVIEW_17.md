# Preview 17 — cotton grass, violet and clover

Baseline 84eb9b5. Replaced three species' target organ meshes across all LODs. Other plant assets, existing GUIDs, shaders, C# renderer, bake path and defaults are unchanged.

- Cotton grass: one irregular opaque ovoid core per culm, 24/12/5 tapered folded bristle bundles per head, embedded in the core. This approximates the wool silhouette without transparency or individual hairs. Still visibly stylized at close range.
- Sweet violet: cordate outline with a real basal notch, rounded lobes behind the petiole and a pointed tip; petiole attachment and original corolla preserved. Leaf outlines remain polygonal at close range.
- White clover: broad obovate leaflets with sampled pale chevron, three per petiole; flower head rebuilt with 22/13/8 overlapping florets instead of 17/13/8. Lower florets bend downward. The simplified florets do not individually model all pea-flower organs.

| Species | LOD 0 vertices before / after | LOD 0 triangles before / after | LOD 1 triangles before / after | LOD 2 triangles before / after |
|---|---:|---:|---:|---:|
| Cotton Grass | 753 / 693 | 818 / 806 | 456 / 438 | 274 / 262 |
| Sweet Violet | 408 / 393 | 510 / 480 | 168 / 160 | 108 / 108 |
| White Clover | 588 / 519 | 656 / 648 | 244 / 244 | 134 / 134 |

References: World Flora Online Eriophorum genus (silky bristles and cottony tufts), https://www.worldfloraonline.org/taxon/wfo-4000013860%3Bjsessionid%3DF1693F0B2594EB76CC06686581857CD9 ; Royal Botanic Gardens Victoria HortFlora White Clover (obovate to orbicular leaflets and pale crescent, clustered florets), https://hortflora.rbg.vic.gov.au/taxon/ad97163c-5340-11e7-b82b-005056b0018f .

Verification: 219 offline tests including exact output hashes, budget ceilings, leaf anchor coincidence, organ counts, nondegenerate triangles, normalized normals and LOD envelopes. Matched CPU views inspected; Unity compilation, lighting/wind and GPU timings remain unverified. Full upstream regeneration still needs the historical dependencies, but the new stage replays directly on preview 16 geometry.
