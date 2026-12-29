# Preview.34 static shader benchmark

Sources: preview.33 (`475d39a`) and preview.34. The `preview33-specialized.csv` diagnostic is the old source with `float _SpecularModel;` changed to `static const float _SpecularModel=1;`. This estimates the cost when old comparison branches have already been optimized away; it is not a dynamic trace of preview.33. All other source, feature defines, compiler flags and target settings are held constant.

`preview33.csv` and `preview34.csv`: 28 shader jobs, each compiled for gfx1100, gfx1151 and gfx1201. Diagnostic: 10 forward shader jobs on the same 3 targets. `comparison.csv` joins these summaries. The harness uses DXC SM6.0 HLSL 2021, -O3, SPIR-V Vulkan 1.1 and LLPC from the supplied v13 lab. Unity API stubs approximate mono rendering, SH, main light and shadow/fog interfaces; no actual Unity shader compiler, Light Volumes, hardware timing, VR stereo or shadow maps. All numbers are static weighted instruction class estimates, including alternate branches; `unknown` opcodes remain listed in the raw summaries. Not cycles.

To reproduce, extract the package at either revision into a separate directory. Copy `harness/` to a disposable run directory and execute:

```sh
python validation-output/harness/run.py /path/to/checkout/Packages/com.silent.silky-grass/Shaders /path/to/rga-min
```

Results, compile logs, native ISA, SPIR-V and `summary.csv` are written in the disposable run directory. For the diagnostic copy the preview.33 Shaders directory, apply the single specialization described above and pass `--specialized` after the lab path. All compilation outputs stay outside the source repository.
