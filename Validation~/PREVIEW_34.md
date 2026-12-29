# Silky Grass preview.34 — specular specialization and lightmap addressing

Baseline: preview.33 (`475d39a`). No rebake, placement format changes, new menus or user settings. Refresh optional generated Light Volumes shaders after updating. Existing default filtered shading is retained, including preview.33's lightmap hemisphere correction. Legacy hidden `_SpecularModel` values are no longer used (materials manually set to experimental A/C now use B).

- Remove the legacy and aggregate-only specular alternatives from all four active blade/plant shaders, retaining the prior default B formula exactly. Retire the hidden selector and update its rendering regression test.
- Pass the already-known surface field cell directly to the inherited HDR lightmap loader, rather than converting to a linear index and then dividing by the field width. Root/triangle atlas widths are always powers of two; use integer shifts/masks instead of general division/remainder. Both layouts address the same stored samples. The validity/direct-light flags and Light Volumes precedence are unchanged. No extra image operations or data.
- Investigated the proposed reduction of adjacent clump-hash multiplications: baseline native ISA already shares the products (one `v_mul_lo_u32` each for X/Z and `v_add_nc_u32` for their neighbours). No hash algorithm or procedural distribution changes. Remaining hash work, FP16, allocation and shadow optimization require separate experiments.

## Fresh static compilation

RGA v13/DXC/LLPC, actual extracted source with Unity interface stubs. 84 before + 84 after + 30 specialized baseline native compilations on gfx1100, gfx1151, gfx1201. All passed; no scratch spills, no image-operation count changes. RDNA 3:

| Variant | Weighted nonmemory before → after | VGPRs before → after | Specialized-before cost (where tested) |
|---|---:|---:|---:|
| Roots, specular only | 7201 → 6688 | 48 → 44 | — |
| Fields, specular only | 7355 → 6842 | 46 → 44 | — |
| Triangles, specular only | 8837 → 8324 | 46 → 44 | — |
| Roots, specular + lightmap | 7666 → 7058 | 53 → 51 | 7159 |
| Fields, specular + lightmap | 7888 → 7297 | 51 → 52 | 7381 |
| Triangles, specular + lightmap | 9382 → 8774 | 51 → 52 | 8875 |
| Custom plants, specular + lightmap | 7469 → 6861 | 54 → 52 | 6962 |
| Field custom plants | 7683 → 7092 | 52 → 56 | 7176 |
| Triangle custom plants | 9177 → 8569 | 52 → 56 | 8670 |

Default filtered comparison shows about 1–1.5% further cost reduction over a statically specialized baseline in the lightmapped RDNA 3 variants; the larger 6–8% production-source reduction includes removal of unexecuted alternate branches. This distinction matters for interpreting actual performance. Some lit field/triangle variants use 1–4 more VGPRs than unspecialized preview.33; all selected plant and both/full variants on gfx1100 match specialized-baseline register counts, and remain within the same modelled register-limited occupancy band as before. Peak VGPR usage in the entire matrix drops from 58 to 56. Base/no-feature variants and shadow/depth compiled metrics are identical. Raw data and reproduction harness under `benchmarks/specular-addressing/`.

## Validation

All 33 offline check scripts passed. Added exact address equivalence tests for power-of-two and non-power-of-two dimensions; updated specular source/Unity test contracts to the sole production shading path. Generated shadow files remain byte-for-byte identical and match forward geometry. Native Unity compilation, visual comparisons and actual frame timings remain outstanding. No terrain material roughness inheritance.
