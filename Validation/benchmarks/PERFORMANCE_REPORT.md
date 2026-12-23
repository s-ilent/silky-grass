# World Grass v0.30.1 — Standalone performance report

## Hardware and protocol

- Editor/player runtime: Unity 2022.3.22f1, Built-in Render Pipeline, Direct3D 11.0 (level 11.1), Gamma color space, Ultra quality, MSAA 2, 1600x900 window, VSync disabled during timing.
- Player: desktop standalone Windows x64 release build (`BuildOptions.None`) with `enableFrameTimingStats=true`, `runInBackground=true`, D3D11 forced. The validation bootstrap loads one supplied benchmark scene per process; no benchmark code was changed.
- Benchmark runner: supplied `WorldGrassBenchmark` component in each saved Renderer Benchmark scene. It measures baseline plus Camera, Native, Regional and Baked backends over 3 supplied views, 3 repeats, 120 warmup frames (+8 delayed-timing frames) and 240 sample frames per run. Only the assigned scene camera is enabled; aggregate canopy and interaction are disabled; animation is frozen.
- Every measured workload has **10,800 timing records** (3 views x 3 repeats x 5 runs x 240 sample frames). GPU timing samples are delayed and sometimes missing; missing GPU values are excluded, never treated as zero. The full per-frame measurements are the `frames.csv` files.
- All workload assets were baked through the normal authoring API. The precision matrix was produced from four separate player builds with the material keywords fixed before build; `environment.txt` in every run records the actual shader keywords and float properties, and all 24 runs passed keyword validation.

## Workload preparation

| Workload | Stored roots | Stored blocks | Renderers (all 4 backends) | Generated asset | Bake + save |
|---|---:|---:|---:|---:|---:|
| 01 Dense field | 265,243 | 1,118 | 3,470 | 392.5 MB | 11.87 s |
| 02 Roadside strips | 118,086 | 514 | 1,590 | 166.4 MB | 6.31 s |
| 03 Disconnected islands | 65,810 | 277 | 865 | 105.2 MB | 5.56 s |
| 04 Large landscape | 265,041 | 1,219 | 3,732 | 368.4 MB | 13.92 s |
| 05 Mixed species | 265,545 | 1,118 | 3,470 | 392.9 MB | 15.67 s |
| 06 Lighting | 265,243 | 1,118 | 3,470 | 392.5 MB | 17.53 s |

These asset sizes contain **all four comparison backends** and both comparison precision variants in the asset source; they are not the size of a single-backend production bake. The underlying metadata is in [benchmark_scenes.csv](benchmark_scenes.csv). Raw scene-preparation logs and player build metadata are in the scratch validation workspace; the four players were each about 1.03 GB because they also contain all six workloads and the capture bootstrap.

## FP32 matrix — backend comparison

Values are **grass cost estimates vs the paired no-grass baseline**, in milliseconds for the whole frame, not isolated grass-pass GPU timestamps. `main` is CPU main-thread frame time; `gpu` is the delayed FrameTimingManager GPU frame time. Each cell lists median delta across views/repeats; full p50/p95 and valid-record counts are in [summary_all.csv](summary_all.csv).

| Workload | Camera main / GPU | Regional main / GPU | Baked main / GPU | Native main / GPU |
|---|---:|---:|---:|---:|
| 01 Dense field | 0.150 / 0.179 | 0.159 / 0.182 | 0.128 / 0.210 | 1.175 / 0.269 |
| 02 Roadside strips | 0.029 / 0.049 | 0.045 / 0.056 | 0.059 / 0.098 | 0.549 / 0.116 |
| 03 Disconnected islands | 0.030 / 0.040 | 0.030 / 0.044 | 0.036 / 0.059 | 0.286 / 0.074 |
| 04 Large landscape | 0.042 / 0.049 | 0.066 / 0.073 | 0.129 / 0.191 | 0.796 / 0.141 |
| 05 Mixed species | 0.162 / 0.191 | 0.155 / 0.196 | 0.157 / 0.228 | 1.139 / 0.224 |
| 06 Lighting | 0.125 / 0.153 | 0.127 / 0.158 | 0.110 / 0.178 | 1.110 / 0.258 |
| **Mean across six** | **0.090 / 0.110** | **0.097 / 0.118** | **0.103 / 0.161** | **0.842 / 0.180** |

Observations:
- **Camera** is the best overall backend and the only one consistently near the low end on both CPU and GPU cost. **Regional** is close behind (about 0.007 ms mean main-thread cost above Camera) and occasionally ties within noise; it adds small carrier-count overhead.
- **Baked** is competitive on CPU in some workloads but is consistently the most GPU-expensive geometry and uses far more asset/geometry memory, especially on large landscapes. It is not a good default.
- **Native** submits fewer vertices due to per-block frustum culling, but its many small draw submissions dominate CPU/render-thread time: mean main-thread delta is ~9.4x Camera, and its per-workload main delta rises to 1.1–1.2 ms on dense and lighting workloads. It is unsuitable as the default for dense grass in this configuration.
- The curved baseline/subtracted deltas are tiny (tens to hundreds of microseconds) because the test scenes are small and the reference desktop was fast. Main-thread and render-thread deltas are more trustworthy than the delayed GPU whole-frame deltas for relative backend ranking. Absolute GPU values were quantized at ~0.03 ms intervals and should not be used as precise isolated pass timings.

## Precision matrix

Same six workloads and backends under four player configurations:

| Config | Camera main / GPU | Regional main / GPU | Baked main / GPU | Native main / GPU |
|---|---:|---:|---:|---:|
| FP32 | 0.090 / 0.110 | 0.097 / 0.118 | 0.103 / 0.161 | 0.842 / 0.180 |
| Mixed | 0.098 / 0.111 | 0.104 / 0.119 | 0.104 / 0.162 | 0.847 / 0.180 |
| Relative projection | 0.095 / 0.111 | 0.102 / 0.119 | 0.108 / 0.161 | 0.841 / 0.175 |
| Mixed + relative | 0.095 / 0.113 | 0.104 / 0.120 | 0.107 / 0.162 | 0.839 / 0.180 |

All four configurations had zero keyword-validation mismatches. Differences from FP32 were within **-0.007 to +0.021 ms** main-thread mean delta on Camera (mean +0.005 to +0.008 ms; i.e. no measurable improvement) and similarly small/inconsistent elsewhere. No configuration showed a reproducible speedup; the **experimental mixed-precision and camera-relative-projection flags should stay off by default**. Mixed precision was still worth fixing because enabling it produced near-black blades before commit `1de21b5`, and users can opt in safely now. See [visual assessment](../visuals/test-range/ASSESSMENT.md#09-large-coordinates--0--1000--10000--100000-m) for the precision visual results.

## Optional lighting features (Lighting workload only)

Single-run comparisons per config (each still 3 views x 3 repeats x 240 samples) on `06 Lighting`, Camera backend:

| Config | main-thread delta p50 | GPU delta p50 |
|---|---:|---:|
| FP32 default (specular on, transmission off) | 0.125 ms | 0.153 ms |
| FP32 + transmission on | 0.148 ms | 0.157 ms |
| FP32 + specular off | 0.127 ms | 0.143 ms |

The no-grass baseline varied across these separate processes (0.243 / 0.290 / 0.256 ms), and the differences are around run-to-run noise. Turning transmission on is cheap in this vertex-driven path and did not change draw calls; turning specular off did not produce a measurable saving. Keep specular enabled by default for appearance control (its visual effect at the supplied cameras is subtle) and keep transmission opt-in for backlit artistic use.

## Geometry, memory and actual submitted work

### Profiler-estimated referenced asset memory (geometry.csv)

`referenced_asset_memory_bytes` estimates memory of distinct referenced meshes/materials/textures per backend, not total process memory. Examples from the FP32 runs (all six workloads in [summary_all.csv](summary_all.csv) sibling raw files):

| Workload | Camera | Native | Regional | Baked |
|---|---:|---:|---:|---:|
| 01 Dense field | 27.09 MB | 4.27 MB | 27.52 MB | 145.45 MB |
| 04 Large landscape | 16.22 MB | 4.28 MB | 26.22 MB | 145.56 MB |
| 05 Mixed species | 28.08 MB | 4.28 MB | 26.55 MB | 145.62 MB |

Carrier **capacity** in `geometry.csv` is not actual GPU work. RenderDoc captures of one Entry-view frame per backend and workload were used to count actual draw submissions and submitted indexed geometry.

### RenderDoc D3D11 frame captures (Entry view, 1600x900)

Raw capture metrics: [renderdocs_metrics.csv](renderdocs_metrics.csv) and [rendercapture_metrics_raw.json](rendercapture_metrics_raw.json). Capture files are kept outside the Git repository in `validation-project/rendercaps2`.

| Workload | Backend | Total scene draw calls | Grass draw calls | Submitted grass indices | Submitted grass triangles |
|---|---|---:|---:|---:|---:|
| 01 Dense field | Camera | 47 | 38 | 4,727,256 | 1,575,752 |
| 01 Dense field | Regional | 49 | 40 | 4,806,342 | 1,602,114 |
| 01 Dense field | Baked | 47 | 38 | 4,625,814 | 1,541,938 |
| 01 Dense field | Native | 268 | 259 | 380,688 | 126,896 |
| 02 Roadside strips | Camera | 21 | 12 | 1,264,224 | 421,408 |
| 02 Roadside strips | Regional | 25 | 16 | 1,336,032 | 445,344 |
| 02 Roadside strips | Baked | 29 | 20 | 2,059,716 | 686,572 |
| 02 Roadside strips | Native | 195 | 186 | 276,240 | 92,080 |
| 03 Disconnected islands | Camera | 20 | 10 | 1,024,338 | 341,446 |
| 03 Disconnected islands | Regional | 22 | 12 | 1,236,528 | 412,176 |
| 03 Disconnected islands | Baked | 22 | 12 | 1,147,713 | 382,571 |
| 03 Disconnected islands | Native | 207 | 196 | 297,264 | 99,088 |
| 04 Large landscape | Camera | 22 | 13 | 1,452,192 | 484,064 |
| 04 Large landscape | Regional | 33 | 24 | 2,786,256 | 928,752 |
| 04 Large landscape | Baked | 47 | 38 | 4,627,305 | 1,542,435 |
| 04 Large landscape | Native | 180 | 171 | 252,240 | 84,080 |
| 05 Mixed species | Camera | 47 | 38 | 4,725,483 | 1,575,161 |
| 05 Mixed species | Regional | 49 | 40 | 4,809,837 | 1,603,279 |
| 05 Mixed species | Baked | 47 | 38 | 4,631,136 | 1,543,712 |
| 05 Mixed species | Native | 270 | 261 | 383,424 | 127,808 |
| 06 Lighting | Camera | 49 | 38 | 4,727,256 | 1,575,752 |
| 06 Lighting | Regional | 51 | 40 | 4,806,342 | 1,602,114 |
| 06 Lighting | Baked | 49 | 38 | 4,625,814 | 1,541,938 |
| 06 Lighting | Native | 273 | 262 | 395,472 | 131,824 |

- For Camera, Regional and Baked, the captured per-view submitted indexed total matches the sum of carrier capacities in `geometry.csv` for all six workloads. For Native, per-view frustum culling rejects most of the 831–3,657 Native renderer components: submitted work is much lower than capacity, yet draw count rises to 171–262 grass draws.
- "Total scene draw calls" includes non-grass full-screen/post/UI/cube draws; grass draw counts are isolated by the grass carrier shader/index signatures. RenderDoc resource allocations for 01 Dense field Entry view were ~91 MB textures and 1.17–146.7 MB buffers depending on backend (Native lowest buffer memory, Baked highest).
- Exact hardware **vertex-shader invocations** are not exposed by these API-level captures and can differ from submitted indices because of vertex reuse/cache behavior. They are reported here as submitted indexed geometry, not as measured VS invocations or as static ISA counts.

## Verdict

Camera-relative rendering backend (the shipped default) is the best overall production choice in this environment. Regional is the closest alternative; Baked trades higher memory/GPU work for no consistent CPU win; Native is a clear CPU loser at these dense workloads. Mixed precision and camera-relative projection remain opt-in correctness/quality features with no measured performance payoff. Root counts around 65k–265k and 100–400 MB generator assets are practical in the desktop validation environment; peak observed bake time is 17.5 s for the densest lighting comparison asset. On lower-end GPUs or larger worlds, draw-call and memory limits—not CPU batching on the reference desktop—are likely to become the practical constraint.
