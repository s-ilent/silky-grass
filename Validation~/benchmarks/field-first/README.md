# Field-first direct-lattice shader compilation

Compare `preview40.csv` against `../review-fixes/preview39.csv` using matching backend, stage, mode and target. The compiler harness extracts the forward/shadow programs and uses the actual package includes with minimal Unity interface shims. It does not exercise the Unity mesh API, native Unity compiler, VR stereo, real shadow textures or hardware timings. Run from this directory with:

```
python harness/run.py /absolute/path/to/Packages/com.silent.silky-grass/Shaders /absolute/path/to/rga-min
```

Uses v13 DXC + LLPC gfx1100/gfx1151/gfx1201. Static weights are not GPU cycles; they sum multiple mutually exclusive paths. 7 programs × 3 targets = 21 successful native compilations, zero scratch spills. Existing forward and caster program files are unchanged; `GrassField.cginc` contains the only HLSL change. Legacy positive-width field materials remain camera relative. Negative width is a uniform internal mode for direct field-local enumeration. No additional shader keyword or texture sample.
