# Silky Grass preview.32 — triangle addressing optimisation

Baseline: preview.31 (`9b0cbcb`), freshly compiled with the same renamed-source harness as the candidates. Toolchain: RGA minimum cost lab v13, DXC to SPIR-V, amdllpc on gfx1100, gfx1151 and gfx1201. Unity interface stubs from the earlier benchmark. This is static weighted instruction cost, not cycle count or timing. Native Unity, stereo, Light Volumes and hardware profiling are not executed.

## Changes

- All triangle record, header and work atlases use power-of-two widths already enforced by the baker. Replace general integer division and remainder with `firstbithigh`/shift and mask.
- A four-texel geometry record starts at an index divisible by four and cannot cross an atlas row. Compute its address once and fetch the four existing texels using constant horizontal offsets. Descriptor records still use general power-of-two atlas lookup.
- Work block capacities are 16, 64 or 256; LOD stride is 1, 4 or 16. Divide the slot by the per-LOD block capacity using shifts, then divide the linear block by the actual peak work blocks per tile. Recover the in-tile block via multiply/subtract and the local rank via mask. Peak and camera window width are deliberately not rounded to powers of two: doing so would increase submitted work.
- All changes are in `GrassTriangles.cginc`, used by the forward and shadow/depth passes. No new uniforms, material keywords, textures or formats. Existing bakes use the same layout. Shared and inline records, root IDs, positions, culling, lighting and LOD remain unchanged. No new menus or settings.

## Static benchmark

| Target | Stage | Variant | Baseline nonmemory | Updated nonmemory | Reduction | VGPR before → after | Image ops | Weighted total before → after |
|---|---|---|---:|---:|---:|---|---:|---|
| gfx1100 | vert | base | 7884 | 7152 | 9.28% | 41 → 40 | 7 | 13044 → 12312 |
| gfx1151 | vert | base | 7726 | 7034 | 8.96% | 38 → 39 | 7 | 12886 → 12194 |
| gfx1201 | vert | base | 7715 | 7033 | 8.84% | 37 → 38 | 7 | 12875 → 12193 |
| gfx1100 | vert | both | 9782 | 9084 | 7.14% | 47 → 47 | 8 | 15602 → 14904 |
| gfx1151 | vert | both | 9590 | 8898 | 7.22% | 47 → 47 | 8 | 15410 → 14718 |
| gfx1201 | vert | both | 9554 | 8872 | 7.14% | 47 → 47 | 8 | 15294 → 14612 |
| gfx1100 | vert | full | 10625 | 9927 | 6.57% | 53 → 53 | 9 | 17025 → 16327 |
| gfx1151 | vert | full | 10431 | 9739 | 6.63% | 52 → 52 | 9 | 16831 → 16139 |
| gfx1201 | vert | full | 10387 | 9705 | 6.57% | 50 → 50 | 9 | 16687 → 16005 |
| gfx1100 | vert | plant | 9577 | 8879 | 7.29% | 49 → 49 | 8 | 16677 → 15979 |
| gfx1151 | vert | plant | 9385 | 8693 | 7.37% | 47 → 47 | 8 | 16485 → 15793 |
| gfx1201 | vert | plant | 9350 | 8668 | 7.29% | 47 → 47 | 8 | 16350 → 15668 |
| gfx1100 | shadow | base | 6162 | 5432 | 11.85% | 30 → 29 | 7 | 11182 → 10452 |
| gfx1151 | shadow | base | 6007 | 5315 | 11.52% | 28 → 28 | 7 | 11027 → 10335 |
| gfx1201 | shadow | base | 5994 | 5312 | 11.38% | 27 → 28 | 7 | 10974 → 10292 |
| gfx1100 | shadow | plant | 5861 | 5131 | 12.46% | 30 → 29 | 7 | 11181 → 10451 |
| gfx1151 | shadow | plant | 5706 | 5014 | 12.13% | 28 → 28 | 7 | 11026 → 10334 |
| gfx1201 | shadow | plant | 5696 | 5014 | 11.97% | 27 → 28 | 7 | 10956 → 10274 |

The atlas-only candidate was compiled as well. The combined candidate reduces static arithmetic cost further in all 18 configurations. All 54 native compilations succeeded. No scratch spills or image operation increases. Some basic RDNA 3.5/4 variants use one more VGPR, without changing the RDNA 3 register allocation band used in the earlier model. The full feature variant retains its previous register pressure. Raw results, including any unclassified opcode, are in `benchmarks/triangle-addressing/summary.csv`.

## Validation

All 33 offline check scripts passed. Three additional tests exercise all supported atlas widths, four-texel record row boundaries, capacities and LODs, non-power-of-two peaks, and random and boundary indices within the 24-bit exact range. Source contracts guard the baker invariants. No other shader source or bake code changed. No rebake required for the data layout; refresh generated Light Volumes shaders if used.

Remaining: hashing and clump cost, non-power-of-two tile/window addressing, specular simplification, FP16 and live GPU/VR validation.
