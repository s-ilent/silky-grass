# Preview.42 — Direct source lightmap references

## Changes
- All new lightmapped explicit-root, triangle and surface-field bakes reference original persistent native HDR atlas textures. No readback, re-encoding or generated irradiance copy. Shader decodes directional light against planting-surface normals. Existing SH, Light Volumes and mixed-light policies remain intact.
- A verified affine field mapping stores two vectors and no additional texture. Other mappings use packed 4-byte atlas addresses (14-bit UV, 4-bit one-based index), or 8-byte wide addresses for larger/more numerous atlases and independent directional normal metadata. The mapping is verified against all occupied cells before selecting affine storage; chart seams and missing cells do not qualify.
- Legacy baked illumination variants remain compatible. Rebuild and save to replace old data; refresh generated Light Volumes shaders. No new controls, shading heuristics or changes to generated shadow passes.

## Calculated storage example
600 x 600 m at 25 cm spacing: 5,760,000 cells. Base 16-byte field payload 87.89 MiB; former 8-byte copied lighting 43.95 MiB. Affine adds zero texture bytes; compact reference adds 21.97 MiB; wide reference adds 43.95 MiB. Original scene atlas is shared, not included in these figures. Actual asset-bundle compression/dependency deduplication not measured.

## Validation
37 offline modules passed (293 unittest cases plus standalone checks), including address packing and affine validation; shadow generation parity passed. 81 native vertex compilations (27 shader configurations across gfx1100, gfx1151 and gfx1201) succeeded without scratch. See `benchmarks/direct-lightmap/summary.csv`. On gfx1100 field specular+lightmap, weighted nonmemory cost: legacy copy 7281, single-atlas reference 7899, affine 7449. VGPRs 49, 47 and 46 respectively. Static weights are not frame timings. Generic reference adds an address lookup compared with affine; directional lightmaps require an additional direction fetch. Multiple-atlas bank variants include alternate paths in static counts.

## Limitations
Maximum 32 distinct atlas pairs per system; additional maps and transient atlas assets warn and use SH fallback. Split grass systems by lightmap region if needed; automatic bank partition remains open. Native HDR only, as before; custom Bakery/RGBM/dLDR not supported. Aggregate canopy not included. Wide address format targets PC graphics hardware. Unity serialization, actual shader compilation in Unity/VRChat, Light Volumes integration, visual parity, player bundle deduplication and real GPU timing remain unverified. Field geometry and colour compression not changed.
