# World Grass test range

Unity 2022.3, Built-in Render Pipeline. Use a disposable test project, not a production world. No external geometry, textures, Ridge City, VRCSDK or UdonSharp are needed for the core visual cases.

1. Open **Tools > World Grass > Examples > Test Range**. Choose Visual cases, a case, then Create and bake scene. Save/discard any modified open scenes when asked. The generator opens a new scene and saves source assets and ordinary Grass System components before baking. It creates a unique folder under `Assets/World Grass Tests`, never overwriting an existing case. The sample is documentation; the editor generator is installed with the package and can be used without importing this sample.
2. Open Game view. The first camera is enabled. To inspect another, select its object under `Test Cameras` and choose **Tools > World Grass > Examples > Use selected test camera**. This also positions Scene view approximately. The Game view camera is the fixed reference. Select a Grass System component to examine its recipe, live materials or generated data.
3. Save changes before closing. For a clean comparison, regenerate the same case in a new folder (same settings and deterministic seed). To discard an entire test, close its scene, then delete its dedicated folder from the Project window. Do not reference test assets from other scenes. A cancelled or failed generation retains the last saved partial case and its folder for diagnosis; it does not remove existing projects or test data.

## Visual acceptance cases

| Case | Setup and expected result |
|---|---|
| Density | Five 4×6 m rectangles at 64, 128, 256, 512, 1024 candidates/m²; no density thinning. Apparent coverage should increase monotonically; inspect close-up and edge-on. Expected stored roots 1536/3072/6144/12288/24576 respectively. |
| Species | Six built-in profiles in separate 4×6 m plots plus one weighted mixture. Default species weight zero, so isolated plots contain only the specified profile. Distinct sizes, colours, lean and wind response should be visible. |
| Slopes and layers | 0°, 25°, 45°, 55°, 70° slopes plus two vertically overlapping flat surfaces. At threshold 50°, the first three and both levels should receive grass, the two steep banks should not. Check roots remain attached on slopes. |
| Placement and inheritance | Green-to-brown texture gradient, alpha vertex AO gradient, and an excluded paving strip. Check grass follows albedo/AO and no grass appears on paving. Placement masks, paint brushes and exclusion volumes are future cases, not simulated here. |
| Wind shelter | Identical rectangular fields and barrier geometry, one with directional shelter baked and one without. Wind +X, strength 0.45. Compare sheltered versus exposed regions and reverse the material wind direction. Clump variation disabled to aid comparison. |
| Interaction (SDK setup) | Two adjacent plots, one receiver-enabled and one reference. Core scene generation does not add a runtime driver. Import Interactive Grass in an SDK project; create/assign field assets, add driver and configure height band, then walk through each plot and test vehicle contact/recovery. Without driver, receiver is not a valid interaction test. |
| Lighting | Four plots with specular/transmission off/on combinations; each has a shadow caster and opposed front/back inspection cameras. Check highlights and transmission are distinguishable, shadow attenuation, no transparent sorting, stable motion. Fixed sun is angled, not exactly aligned to the cameras. |
| LOD and canopy | Two 8×100 m strips; one normal blade LOD, one optional aggregate. Walk the camera along the strip and inspect 12, 24, 48, 96 m transitions; no abrupt loss of colour/coverage or visible popping. Compare canopy against bare ground beyond its range. |
| Large coordinates | At X=0/1,000/10,000/100,000 m, four neighbouring plots (FP32, mixed, relative, mixed-relative), each 4×5 m. Fixed local cameras and zero clump variation. Look for jitter, quantization, clipping and changed lighting. These are comparative world-space tests, not a floating-origin implementation. Plot positions differ by 5 m; exact root/geometry correspondence at huge coordinates is not assumed. |

The visual scenes are intentionally separate: load one at a time to reproduce a case, and keep the generated hierarchy free of custom components. Fixed cameras do not replace actual headset/stereo/mirror evaluation. Grass geometry is not benchmarked in these multi-patch scenes.

## Benchmark suite

Import **Standalone Renderer Benchmark** from the package's Samples list (update an older imported copy; do not leave both versions of the script). In Test Range, choose Benchmarks, workload and precision profile. The generator creates one independent scene, a single Grass System with all four backends from the same baked roots, and a configured benchmark runner with three fixed views. Only one camera is enabled. Do not switch test cameras in a benchmark scene; the runner moves the assigned first camera itself. Use a standalone Development Player with Frame Timing Stats enabled and fixed resolution/API/quality. The benchmark scene must not be uploaded to VRChat.

| Workload | Planting geometry | Candidate ceiling |
|---|---|---:|
| Dense field | 24×24 m at 512/m² | 294,912 |
| Roadside strips | Two 2×64 m strips at 512/m² | 131,072 |
| Disconnected islands | Nine 4×4 m islands at 512/m² | 73,728 |
| Large landscape | 96×48 m at 64/m² | 294,912 |
| Mixed species | 24×24 m, default + six weighted profiles, 512/m² | 294,912 |
| Lighting | 24×24 m at 512/m² with shadow caster | 294,912 |

Actual stored roots are lower because the benchmark preserves ordinary clumping. Aggregate and interaction are disabled in the benchmark. Baseline and four backends rotate over three repetitions; defaults 120 warmup frames (+8 delay), 240 sample frames. For Light Volumes, install 3.x and enable its receiver in the Lighting workload. **Add real upstream volume data and verify illumination** before benchmarking the LV path; no synthetic LV data or SDK components are created here. Keep the same lighting data and scene conditions when comparing runs.

Outputs under `Application.persistentDataPath/WorldGrassBench_*`:
- `frames.csv`: raw frame timings and paired no-grass baseline; blank unsupported GPU timing.
- `environment.txt`: actual keywords, device, quality, stored roots/blocks, bake-and-save duration and grouped data-file size. Build duration includes asset save and source-to-bake processing, not initial scene construction. These generated asset numbers include all four backends; manual old runner setups may leave them zero.
- `geometry.csv`: renderer count, unique mesh vertices, renderer vertex/index capacity (sum over renderers before frustum/candidate rejection or stereo), estimated runtime memory of distinct referenced meshes/materials/textures per backend. Shared resources may be counted in each backend; this is not total GPU residency or actual submitted vertex invocations.

See the benchmark sample README for analysis scripts and caveats. Use GPU captures to determine actual vertex invocations, draw counts, shader execution and bandwidth. No frame-time measurements are supplied with this release.

## Edit Mode tests

See `Documentation~/TestRange.md` in the package for the optional Unity Test Framework lifecycle suite and instructions. Offline tests do not execute Unity APIs.
