# Silky Grass test range

Unity 2022.3, Built-in Render Pipeline. Use a disposable test project, not a production world. No external geometry, textures, Ridge City, VRCSDK or UdonSharp are needed for the core visual cases.

1. Import **Visual Test Range** from Silky Grass in Package Manager. Open `Silky Grass Test Range.unity` in the imported sample folder. The scene already has nine numbered station groups, source geometry, Grass System components, lighting and inspection cameras. No generator or setup script is needed.
2. Expand the desired station and its **Grass systems** group. Select an individual Grass System, then press **Build Grass**. Save the generated data under the imported sample's folder (not in Packages). Save the scene after each bake. Only build the cases you intend to inspect; no baked grass resources are shipped.
3. Under **Inspection cameras**, select the camera for the case. Use the ordinary Camera component enabled checkbox: turn off the previous camera and enable the desired one. In Scene view, select a station and press F to frame it. Only the first camera starts enabled. Stations are spaced apart to avoid overlapping visible grass, but this scene is not a performance workload.
4. For lighting, wind, and precision comparisons, configure the generated materials after the first build as indicated below. These live settings are not currently part of the serialized Grass System recipe. For a clean reset, use a fresh disposable test project/import (do not overwrite a modified sample or reference its assets in other scenes).

The `.unity` scene and native source mesh/material assets are supplied as serialized files, with stable sample GUIDs. They have been structurally checked offline, but not opened or baked in Unity here. If the source quad does not import, report the exact Unity error rather than replacing it with a plane that lacks vertex AO.

## Visual acceptance cases

| Case | Setup and expected result |
|---|---|
| Density | Five 4×6 m rectangles at 64, 128, 256, 512, 1024 candidates/m²; clump density variation disabled; runtime LOD thinning still applies. Apparent coverage should increase monotonically; inspect close-up and edge-on. Expected stored roots 1536/3072/6144/12288/24576 respectively. |
| Species | Six original ribbon profiles in separate 4×6 m plots plus one weighted mixture. Default species weight zero, so isolated plots contain only the specified profile. Distinct sizes, colours, lean and wind response should be visible. |
| Slopes and layers | 0°, 25°, 45°, 55°, 70° slopes plus two vertically overlapping flat surfaces. At threshold 50°, the first three and both levels should receive grass, the two steep banks should not. Check roots remain attached on slopes. |
| Placement and inheritance | Green-to-brown texture gradient, alpha vertex AO gradient, and an excluded paving strip. Check grass follows albedo/AO and no grass appears on paving. Three additional plots test a linear texture mask, a vertex-colour mask, and a rotated disabled Box Collider. The two masks increase density along X and reduce height along Z; the box leaves a diagonal gap without changing the ground. Paint brushes remain future work. |
| Wind shelter | Identical rectangular fields and barrier geometry, one with directional shelter baked and one without. After baking, set both patches' blade material wind direction to +X and strength to 0.45. Compare sheltered versus exposed regions and reverse the material wind direction. Clump variation disabled to aid comparison. |
| Interaction (SDK setup) | Two adjacent plots, one receiver-enabled and one reference. The scene does not include a runtime driver. Import Interactive Grass in an SDK project; create/assign field assets, add driver and configure height band, then walk through each plot and test vehicle contact/recovery. Without driver, receiver is not a valid interaction test. |
| Lighting | Four named plots for specular/transmission off/on combinations; after building, set the two Lighting toggles on each patch to match its name. each has a shadow caster and opposed front/back inspection cameras. Check highlights and transmission are distinguishable, shadow attenuation, no transparent sorting, stable motion. Fixed sun is angled, not exactly aligned to the cameras. |
| LOD and canopy | Two 8×100 m strips; one normal blade LOD, one optional aggregate. Walk the camera along the strip and inspect 12, 24, 48, 96 m transitions; no abrupt loss of colour/coverage or visible popping. Compare canopy against bare ground beyond its range. |
| Large coordinates | At X=0/1,000/10,000/100,000 m, four neighbouring plots (FP32, mixed, relative, mixed-relative), each 4×5 m. Fixed local cameras and zero clump variation. After baking, set Mixed precision and Camera-relative projection in each patch's Appearance > Detail to match its name. Look for jitter, quantization, clipping and changed lighting. These are comparative world-space tests, not a floating-origin implementation. Plot positions differ by 5 m; exact root/geometry correspondence at huge coordinates is not assumed. |
| Plant geometry | Seven plots: folded sedge, bunchgrass, seed heads, white and pink flowers, broadleaf rosettes, and mixed meadow. Check opaque silhouettes, independent bloom colour, wind and density transitions. |

The nine stations share a single scene. Use a station-specific camera and build only the relevant grass systems when isolating a case. Keep generated hierarchies free of custom components. Fixed cameras do not replace actual headset/stereo/mirror evaluation. Grass geometry is not benchmarked in these multi-patch scenes.

## Benchmark suite

Import **Standalone Renderer Benchmark** separately. It includes six saved workload scenes, each with one Grass System set to all four backends, a single enabled camera, and the existing benchmark component with three fixed views. Build the Grass System and assign its rendered root to the benchmark component's Grass Root field. Choose precision and Light Volumes options in the usual grass/material inspectors. See that sample's README for running the benchmark. Do not include the benchmark sample in VRChat uploads.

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
- `environment.txt`: actual keywords, device, quality, stored roots/blocks, bake-and-save duration and grouped data-file size. The saved scenes start with these optional bake metadata fields unset (zero); collect them separately if needed.
- `geometry.csv`: renderer count, unique mesh vertices, renderer vertex/index capacity (sum over renderers before frustum/candidate rejection or stereo), estimated runtime memory of distinct referenced meshes/materials/textures per backend. Shared resources may be counted in each backend; this is not total GPU residency or actual submitted vertex invocations.

See the benchmark sample README for analysis scripts and caveats. Use GPU captures to determine actual vertex invocations, draw counts, shader execution and bandwidth. No frame-time measurements are supplied with this release.

## Edit Mode tests

See `Documentation~/TestRange.md` in the package for the optional Unity Test Framework lifecycle suite and instructions. Offline tests do not execute Unity APIs.

**Painted density:** inspect the saved erased circle with a restored centre in Placement and inheritance, then try Paint/Erase, Undo, Fill/Clear and rebuild.

### Custom plant import fixtures

The `Custom Plants` folder includes the Plant Lab tussock, rosette and poppy from the low-poly procedural study. To inspect them, add a species to any suitable plot, select Custom geometry, assign the imported template, click Use mesh dimensions and lower the density to suit the plant. The sample scene itself retains the existing 51 systems and 55 cameras. For the first template integration pass, the new assets are exercised by the editor test suite rather than adding another preconfigured plot whose ScriptedImporter references would need verification in Unity.
