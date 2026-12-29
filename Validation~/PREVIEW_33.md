# Silky Grass preview.33 — inherited lightmap hemisphere response

Baseline preview.32 (`0349b61`). Bright blade undersides were observed with lightmap lighting. The existing code decoded the source directional lightmap against the planting normal at bake time and then applied that value as uniform diffuse irradiance, regardless of the visible leaf face. A separate root-tint or direct-light issue was not excluded.

- `GrassBakedHemisphere` estimates irradiance from the upper hemisphere using the blade normal oriented to the actual rendering view (orthographic views use the constant view direction). Smooth sign orientation near silhouettes; 15% lower-hemisphere floor approximates bounce. Vertical faces at full normal detail receive 57.5% of the former inherited diffuse term, upward faces 100%, downward faces 15%. As blade detail fades, the aggregate response preserves ground matching above the planting plane and attenuates below it. This is a heuristic; the stored scalar lightmap cannot recover a real directional distribution.
- Applied only to valid inherited baked illumination, in all four blade/plant shaders. LV replacement retains priority; additive LV is not attenuated. Missing samples and non-lightmapped variants retain SH fallback. No changes to direct light, transmission, specular, root tint, geometry, shadow/depth programs, textures, settings or data formats.
- Existing baked materials do not need a rebake; refresh generated Light Volumes shaders if installed.

## Static compilation

RGA v13/DXC/SPIR-V/amdllpc, using the existing Unity interface stub harness, with fresh baseline and updated compilation. 42 native compilations per version, 84 total, on gfx1100/gfx1151/gfx1201. All succeeded; no scratch spills; no additional image operations. Base (no lightmap/specular) configurations retain identical weighted costs, register counts and image counts. Lightmap variants do add vertex arithmetic and in some variants register pressure.

| RDNA 3 variant | Weighted nonmemory before → after | VGPR before → after | Image ops before → after |
|---|---:|---:|---:|
| roots / base | 5575 → 5575 | 43 → 43 | 9 → 9 |
| roots / both | 7368 → 7666 | 47 → 53 | 10 → 10 |
| roots / lightmap | 5743 → 6050 | 43 → 43 | 10 → 10 |
| field / base | 5759 → 5759 | 42 → 42 | 3 → 3 |
| field / both | 7590 → 7888 | 47 → 51 | 4 → 4 |
| field / lightmap | 5956 → 6274 | 42 → 42 | 4 → 4 |
| triangles / base | 7152 → 7152 | 40 → 40 | 7 → 7 |
| triangles / both | 9084 → 9382 | 47 → 51 | 8 → 8 |
| triangles / lightmap | 7328 → 7646 | 41 → 41 | 8 → 8 |
| custom / base | 5346 → 5346 | 42 → 42 | 9 → 9 |
| custom / both | 7171 → 7469 | 48 → 54 | 10 → 10 |
| custom / lightmap | 5633 → 5848 | 47 → 39 | 10 → 10 |
| field / plant | 7385 → 7683 | 49 → 52 | 4 → 4 |
| triangles / plant | 8879 → 9177 | 49 → 52 | 8 → 8 |

The measurements are static instruction-class weights, not GPU timings. Stub compilation is not Unity D3D11 or VR validation. Raw comparison in `benchmarks/baked-hemisphere/comparison.csv`.

## Validation

All 33 offline check scripts passed (the initial serial run reached the surface-field check before timeout; the six remaining scripts were rerun in parallel and passed). New reference tests cover orientation invariance, sloped ground, upright/downward faces, aggregate handoff, missing samples and Light Volumes precedence. Unity rendering and actual perceived brightness are not verified. Test a representative grazing-light scene both above and below the planting surface, on slopes and in VR.
