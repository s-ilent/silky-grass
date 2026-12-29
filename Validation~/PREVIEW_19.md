# Preview 19 — whole-bed mixture study

Baseline eb0be2a. No geometry, shader, baker, preset weights or runtime changes. Documentation, offline evaluation and tests only.

## Method

Render 4 × 4 m flat plots, seed 1978, three fixed LODs, using the actual indexed meshes and current profile dimensions. Six recipes × 16 seeds on 8 × 8 m plots for budget statistics. NumPy RNG approximates Unity scatter; not a bit-exact System.Random replay. Default clump hash, density/height blending, tile size, custom grouping, Morton order, local shuffle, capacity and nested ranks are modeled. Width/height draws and yaw are independent approximations; no projected-size gating, band fade, wind, ground tint, surface masks, camera culling or actual Unity shader lighting. Flat per-face diffuse and vertex colors only. Plan cover is vertical projection raster occupancy on the 4 × 4 m plot (400 × 400), not visual screen coverage. Nominal counts include all candidate roots; mean budgets below include clump and rank thinning.

| Recipe | Avg triangles/m² L0 / L1 / L2 | Far root retention | Plan cover L0 / L1 / L2 | Legacy near padding proxy |
|---|---:|---:|---:|---:|
| Flowering meadow | 6,559 / 806 / 132 | 6.5% | 16.6% / 10.5% / 3.4% | 6.21× |
| Roadside verge | 4,919 / 681 / 115 | 6.5% | 21.5% / 13.8% / 4.5% | 7.55× |
| Woodland floor | 10,104 / 1,156 / 245 | 7.1% | 37.7% / 22.7% / 5.7% | 5.32× |
| Wet meadow | 8,309 / 1,129 / 209 | 6.6% | 20.1% / 12.8% / 4.1% | 4.06× |
| Blue and white flower bed | 28,597 / 3,165 / 477 | 7.0% | 20.0% / 10.4% / 2.4% | 1.83× |
| Ornamental border | 16,094 / 1,837 / 365 | 8.4% | 23.4% / 13.8% / 4.3% | 4.36× |

Legacy padding proxy assumes every block is visible, fully allocated and unsplit; excludes adaptive capacity, camera lists and culling. It is a deliberately pessimistic full-block envelope, not a measured or predicted submission count. Default adaptive capacities should reduce this; profile in Unity. Far root retention is not exactly 1/16 because every nonempty group contributes rank zero. Field poppy retains ~13.5% vs ~6.3% lush grass; this shifts relative composition.

## Spatial preference experiment

Reassign species labels to the same candidate positions without changing any species totals, using weighted draws around three independent centers per custom species; remaining positions receive the original ribbon species totals. This is a counterfactual, not a production algorithm: no change to editor scattering. It improves visible colony formation, particularly poppies and flower beds. The 1 m cell count variance/mean is a simple dispersion proxy, not a habitat or quality metric.

| Recipe | Mean custom-species dispersion existing / experimental | Near triangle count unchanged |
|---|---:|---:|
| Flowering meadow | 0.73 / 4.87 | 104,742 |
| Roadside verge | 0.87 / 4.93 | 85,389 |
| Woodland floor | 0.85 / 7.01 | 161,471 |
| Wet meadow | 1.10 / 4.95 | 121,064 |
| Blue and white flower bed | 0.81 / 14.07 | 457,204 |
| Ornamental border | 0.93 / 5.51 | 264,664 |

## Recommendations

1. Add opt-in editor-only species spatial preference with controllable scale and strength; preserve default grass scatter path and existing recipes. The finite-plot experiment is not yet a suitable streaming world-space algorithm.
2. Inspect the near/mid/far handoff in Unity using the saved test range and real ground materials. Do not infer GPU time from retained triangle counts. Consider custom-species rank balance separately; avoid removing rare plants abruptly.
3. Treat dense flower-only recipes as local beds. Validate camera carrier padding and renderer counts; no change to default density or renderer until measurements support it.

Reproduce: `python Tools/FlowerLibrary/evaluate_mixtures.py /path/to/output` (NumPy, Pillow, Numba recommended). JSON retained in this repository; PNGs generated on demand.
