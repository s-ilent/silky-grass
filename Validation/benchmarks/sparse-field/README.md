# Native sparse field comparison

Baseline preview.49 (`5525dd2`) vs preview.50, using the v13 RGA/DXC cost lab, actual extracted shaders and simplified Unity interface headers. 24 baseline, 24 dense candidate and 24 sparse candidate native compilations (eight stage/feature combinations on gfx1100/gfx1151/gfx1201). Includes plain field, lightmap references, BC5 slopes/affine lighting, planar affine lighting, painted mixture, paired mixture and basic/painted shadow variants. All 24 dense candidate metric rows are exactly equal to their baseline. Sparse candidates add one static texture instruction and 1.99–3.15% weighted non-memory arithmetic, with 0–1 additional VGPRs and zero scratch. This is not actual Unity, GPU execution, frame time, variant stripping or external Light Volumes validation.

Run the baseline harness against preview.49 shader sources with `SG_BASELINE=1`; omit it for preview.50:

```sh
python Validation/benchmarks/sparse-field/harness/run.py Packages/com.silent.silky-grass/Shaders /path/to/rga-min
```

The harness writes `summary.csv` and transient compiler files. Only the actual result CSVs and harness sources are retained here.
