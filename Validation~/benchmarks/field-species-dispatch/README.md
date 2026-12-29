# Native paired field species comparison

Baseline preview.48 (`a178d89`) versus preview.49. 18 baseline and 36 candidate native compilations using the v13 RGA/DXC cost lab, DXC SPIR-V and LLPC gfx1100/gfx1151/gfx1201. The harness uses the actual shader sources with simplified Unity stand-in interfaces. No Unity, GPU execution or external Light Volumes integration. Weighted static counts are not measured cycles. The paired path is only used for a draw crossing a species boundary.

Run baseline on the original revision with `SG_BASELINE=1` (POSIX shell):

```sh
SG_BASELINE=1 python Validation/benchmarks/field-species-dispatch/harness/run.py Packages/com.silent.silky-grass/Shaders /path/to/rga-min
```

Run candidate without the environment variable. The harness writes `summary.csv` and transient compiler files. The archive retains only harness sources and the CSV comparisons. Compare like modes (pair_basic/basic, pair_lit/lit, pair_mixture/ribbon_mixture, pair_gradient/gradient) within each stage and target. The non-paired metric rows are identical across revisions. All runs pass with zero scratch.
