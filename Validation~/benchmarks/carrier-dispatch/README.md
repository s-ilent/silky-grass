# Carrier dispatch native comparison

Compare preview.46 (`47ed712`) and preview.47. The harness extracts the actual forward and generated shadow vertex programs with the repository's simplified Unity interface headers. It uses the v13 DXC/LLPC cost lab and targets gfx1100, gfx1151 and gfx1201. No Unity, external Light Volumes package or hardware execution. Weighted non-memory instruction sums are static estimates including alternate branches, not measured cycles or a dynamically selected ring cost. The triangle multi-rectangle branch has one extra coherent tile-offset Load; rectangle/direct paths bypass it. Field placement adds no texture load. `baseline.csv` and `preview47.csv` contain all 72 native runs (36 per revision); zero scratch on both.

Run on either revision from the repository root:

```sh
python Validation/benchmarks/carrier-dispatch/harness/run.py Packages/com.silent.silky-grass/Shaders /path/to/rga-min
```

Modes: basic uses surface colour and normals; lit adds specular + direct lightmap reference; custom adds custom plant attributes to lit; gradient uses BC5 gradients, specular and affine lightmap; mixture uses species mixture, paint, custom geometry and specular. Shadow runs use the generated shadow programs. Generated temporary shader sources and native assembly are intentionally excluded from the source archive.
