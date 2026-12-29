# Preview 14 validation

Baseline: preview 13 (`e33db39`). The only Unity asset changes are the two hero plant geometry payloads and package version; no renderer, shader, grass template, baker, placement or preset changes.

| Species | LOD | Vertices before → after | Triangles before → after | Organ components retained | Minimum silhouette IoU (six views) |
|---|---:|---:|---:|---:|---:|
| English Lavender | 0 | 1011 → 579 | 1296 → 744 | 81/81 | 99.62% |
| English Lavender | 1 | 522 → 306 | 624 → 336 | 57/57 | 99.38% |
| English Lavender | 2 | 288 → 168 | 330 → 174 | 33/33 | 99.40% |
| Red Spider Lily | 0 | 1036 → 866 | 1170 → 950 | 96/96 | 99.45% |
| Red Spider Lily | 1 | 526 → 466 | 534 → 474 | 56/56 | 99.38% |
| Red Spider Lily | 2 | 369 → 309 | 342 → 282 | 46/46 | 99.03% |

- Lavender: collapse submillimetre poles on each floret and narrow leaf endpoints. Preserve all individual florets and stem curves. Pole normals and positions are averaged, not lossless; shading differences are localized. Lily: collapse tepal roots and small anther endpoints; remove two intermediate rings from each straight near-LOD pedicel. Preserve all curved filament tubes and the recurved tepal profiles. The largest lily height change is 0.20 mm.
- 16-bit near carrier capacity for a requested 256 roots: lavender 64 → 64, lily 32 → 64. This is a theoretical packing improvement, not a measured draw-call or frame-time result.
- `python -m unittest discover -s Checks -p 'check_*.py'`: **214 passed**. Includes exact output triangle attribute hashes, unchanged shader hashes, component counts, carrier capacity and existing mesh validation. Existing tests emit resource warnings; no failures.
- Clean input replay from git baseline produced byte-identical assets; running the reducer twice left output unchanged. Full procedural regeneration still requires the external upstream inputs listed in the tool README and was not run.
- `compare_hero.py` rendered six orthographic views per LOD at 360 × 360, using the same extent, background and neutral light for each before/after pair. Silhouette intersection-over-union is computed from non-background pixels; the maximum mean absolute RGB error across these views is 5.20/255 for lavender and 1.77/255 for lily (on the union of foreground pixels). Raw metrics in `hero_plant_preview14_comparison.json`. These are static CPU previews, not Unity renders or VR performance tests.
- Unity compilation, editor lifecycle tests, VRChat deployment and actual GPU measurements are still outstanding.
