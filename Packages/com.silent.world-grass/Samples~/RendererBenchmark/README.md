# Standalone renderer benchmark

Use a disposable Unity 2022.3 Built-in desktop test project, not a VRChat upload scene. This sample is deliberately outside the runtime package; importing it adds a normal MonoBehaviour which is **not** a supported VRChat world behaviour. The production grass has no dependency on it.

For the generated suite, import this sample and choose **Tools > World Grass > Examples > Test Range > Benchmarks**, then select a workload and precision profile. It creates a new scene and automatically wires the runner, one camera, three fixed views, and all four comparison backends. See the Visual Test Range guide. Do not add a second runner. The manual setup below is still supported.

1. Create comparison surfaces using Tools > World Grass > Examples > Create Comparison Surfaces. Save the scene, create a Grass Patch from the selected example surfaces and build with all four comparison backends. Leave aggregate and interaction disabled for a fair initial comparison. Add a directional light, one enabled camera, and no other active cameras/animation scripts. Keep the same scene for all runs.
2. Import this package sample (or copy its C# file into Assets in the disposable project). Create an object with `WorldGrassBenchmark`, assign the generated Grass Patch scene root and the test camera. Default views correspond to the included comparison surfaces. Replace views if using your own world.
3. Enable Frame Timing Stats in Player settings and use a desktop standalone Development Player or a release player with timing enabled. Choose a fixed output resolution, graphics API and quality level; disable XR for this first comparison. Play Mode is useful for checking the workflow but Editor timing is not suitable for deciding the final backend.
4. On start the runner cycles baseline (all four backend groups off) and each of the four renderers, across four fixed views, three repeated rounds. Each run waits 120 warmup frames plus 8 for delayed timing, then samples 240 frames. No interaction or canopy workload should be present; the shared canopy is explicitly disabled during tests. Wind can be frozen across all cases. Run order rotates across repeats. Timing data are buffered in memory until completion to avoid writing disk files during measurement.
5. Retrieve `frames.csv`, `geometry.csv` and `environment.txt` from the path reported in the log under `Application.persistentDataPath`. Run `python Checks/summarize_benchmark.py path/to/frames.csv` from the archive to produce a summary. GPU timings may be absent; missing values are not treated as zero. The baseline is paired by view/repeat, but subtracting frame medians is only an estimate, not a GPU timestamp around the grass draw.

The geometry report lists per-backend mesh/render capacity and Profiler-estimated referenced asset memory, not submitted or visible primitives, draw counts or GPU residency. Generated test cases additionally record stored root/block count, generated asset file size (all four backends), and bake-and-save duration.

Unity 2022.3 FrameTimingManager reports delayed whole-frame timings and incurs profiling overhead. It cannot supply pipeline counters or isolate the grass render pass. Use GPU captures for vertex invocations, primitive counts, texture bandwidth, shadow passes and actual draw time. VR, mirrors and Udon must still be validated separately. This runner has not been compiled or executed in Unity in the development environment.

## Final precision A/B test (0.23)

No shader changes are made by the benchmark. Configure the **blade materials** in
Edit Mode before each run so the desired variants are present in a standalone
build; runtime-only keyword changes can be stripped. Do not change any other
material properties, source geometry, bake settings, or camera positions.

Run the same scene with the following independent material configurations. Set
`runLabel` on the benchmark component to match. Baked control is unaffected.

| Run | Mixed precision | Camera-relative projection |
| --- | --- | --- |
| FP32 | Off | Off |
| Mixed | On | Off |
| Relative | Off | On |
| Mixed-relative | On | On |

For a shorter first pass, compare FP32 and Mixed-relative, then isolate either
option only if the combined result is meaningfully different. Keep the same
Light Volumes configuration across runs; first validate without optional
interaction and canopy, then test them in the actual target scene.

`environment.txt` now records the run label, actual shader names, sorted material
keywords, and precision property values grouped by backend. Counts are material
slots, not draw calls. This does not prove that min16float is executed natively.
Review the metadata to ensure each run used the intended options. Use:

```
python Checks/compare_benchmark.py FP32/frames.csv Mixed-relative/frames.csv
```

The comparison pairs identical view/backend/repeat and subtracts each run's own
no-grass median. Negative change means lower estimated grass cost. Missing data
stays blank; percentages are omitted for nonpositive baseline-adjusted costs.
Treat changes smaller than repeat-to-repeat variation as inconclusive. Run labels
and metadata are not validated automatically by the Python script. Do not infer
an FPS improvement from static ISA or from a single run.
