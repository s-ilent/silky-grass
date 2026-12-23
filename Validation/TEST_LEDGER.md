# World Grass v0.30.1 validation — test ledger

Status: validation sprint complete for the clean Unity 2022.3 Built-in RP desktop baseline, Test Range visuals and standalone benchmark matrix. VRChat world build/upload/in-client/headset validation was explicitly skipped because target runtime validation was outside the test scope; it is not claimed as passing.

## Environment

- Repository: `WorldGrass` at v0.30.1 (`2d8ee6c`) plus validation commits on `main`.
- Clean Unity project: `validation-project/Unity2022Clean`, Unity 2022.3.22f1, Built-in Render Pipeline.
- Project graphics: Gamma color space, Ultra quality, MSAA 2, standalone resolution 1600x900, VSync disabled by benchmark runner.
- Separate optional-dependency project: `validation-project/Unity2022VRC`, Unity 2022.3.22f1 with VRChat SDK Worlds/Base 3.10.4 and upstream VRC Light Volumes 3.0.1. No world build or upload was run during this validation.

## Executed evidence

| ID | Check | Result | Evidence |
|---|---|---|---|
| B1 | Offline numerical/source-contract suite: `python -m unittest discover -s Checks -p "check_*.py" -v` | **164/164 pass** (intentional shader-hash fixtures refreshed for the mixed-precision fix) | [Validation/offline_tests.txt](offline_tests.txt) |
| B2 | Clean package import/compilation | **Pass**, exit 0, no C#/shader compilation failures | `import1.log` |
| B3 | Existing Unity Edit Mode lifecycle tests | **6/6 pass** | `editmode_existing.xml` |
| B4 | Baseline sample-scene/reference tests (new) | **3/3 pass** | `editmode_baseline.xml` |
| B5 | Extended authoring/lifecycle Unity tests (new) | **9/9 pass** | `editmode_extended2.xml` |
| B6 | Mixed-precision GPU rendering regression (new) | **1/1 pass**; FP32 luma 0.3785, mixed 0.3786, ratio 1.000; mixed+relative 0.3786, ratio 1.000 | [rendering_regression.xml](rendering_regression.xml) |
| B7 | Generated-asset storage smoke test | **Pass** (RGBA16 UNorm, mesh/material/texture sub-assets survive import, temporary asset removed) | included in B4 |
| B8 | Test Range bake and capture | **40/40 systems baked/cached; 44/44 supplied cameras rendered at 1600x900; errors.txt empty** | [Validation/visuals/test-range/build.csv](visuals/test-range/build.csv), [cameras.csv](visuals/test-range/cameras.csv) |
| B9 | Same-patch lighting sweep / precision sweep / LOD sweep / canopy A/B / Play Mode wind motion | **All 6 explicit validation-harness tests completed, exit 0** | manifests under [Validation/visuals/test-range](visuals/test-range) |
| B10 | Standalone benchmark matrix (FP32, Mixed, Relative, Mixed-relative x 6 workloads) | **24/24 runs complete**, 10,800 timing records each; 0 environment-keyword mismatches | [summary_all.csv](benchmarks/summary_all.csv), raw `frames.csv`/`geometry.csv`/`environment.txt` |
| B11 | Optional lighting benchmark runs (Lighting workload) | **2/2 runs complete** (transmission on, specular off), 10,800 rows each | under [Validation/benchmarks](benchmarks) |
| B12 | RenderDoc frame captures | **24/24 captures valid**; grass draw/submitted-index metrics extracted for every workload/backend | [renderdocs_metrics.csv](benchmarks/renderdocs_metrics.csv) |
| B13 | Optional VRChat/UdonSharp/Light Volumes pre-build integration probe | **Clean compile with VRCSDK 3.10.4 + Light Volumes 3.0.1; 0 UdonSharp compile errors; optional field assets and interaction component/backing created; generated Light Volumes shaders supported and error-free; material keywords verified** | [vrchat_validation.txt](vrchat_validation.txt) |
| B14 | VRChat world build / upload / client / stereo / headset | **Not run** — user withdrew authorization for any VRC world build; skipped entirely | Not claimed |

## Baseline scene checks (B4)

- World Grass Test Range opened in Unity with **40 Grass System components**, **44 cameras**, exactly one initially active camera, and 7 species-configured systems. All serialized objects, source meshes, renderers, materials, cameras and scene references resolved. Every system resolved its surface list and had no build blocker.
- All six Renderer Benchmark scenes opened with one Grass System, all four backends requested, optional canopy/interaction disabled, three assigned benchmark views, one enabled benchmark camera and an unassigned `grassRoot` as shipped.
- No missing scripts, unreadable source meshes, missing material slots or unresolved scene assets.

## Extended authoring/lifecycle coverage (B5)

Fixture: isolated GUID-named folder, 1 m² readable quad, 32 blades/m² deterministic bake.

| Requirement | Test(s) executed | Result |
|---|---|---|
| First build | `FirstBuildAndReopen`, plus 40 Test Range and 6 benchmark builds | Pass |
| Repeated rebuild | `RepeatedRebuildsRetainThenReleaseOnlyObsoleteGenerations` (3 rebuilds before save; all retained until save, then only current sub-assets remain) | Pass |
| Save and reopen | `FirstBuildAndReopen`, `LiveAppearanceOverridesSurviveRebuildAndSpeciesStayIndependent` | Pass |
| Rebuild and discard scene changes | `DiscardRebuildRecoversSavedGeneration` | Pass |
| Remove grass / rebuild after removal | `RemoveAndRebuild`, `RemoveGrassDiscardRestoresSavedGeneration` | Pass |
| Failed or cancelled build | `FailedRebuildPreservesPreviousOutput`, `RebuildCancellationAtEveryStagePreservesPreviousOutput` (5 stages), `FirstBuildCancellationLeavesNoAssetOrOutput` (2 stages) | Pass |
| Duplicate Grass System and duplicate scene | `DuplicateCannotOverwriteOriginalAsset`, `DuplicateComponentRequiresIndependentBuildAndUndoRestoresState`, `DuplicateSceneProtectsOriginalAssetsAndBuildsIndependentData` | Pass |
| Delete component / orphan cleanup | `UnusedSceneAssetIsEligibleForTrashOnlyWhenUnreferenced` (component deletion preserves rendered root; unreferenced container eligible for Trash) | Pass |
| External references / closed scenes / prefabs | `ExternalClosedScenePrefabAndLoadedReferencesProtectGrassData` (closed normal scene, prefab and loaded component all defer retirement; cleanup succeeds after removal) | Pass |
| Undo / redo | `DuplicateComponentRequiresIndependentBuildAndUndoRestoresState` (density and species edits, component delete/restore) | Pass |
| Live material overrides | `LiveAppearanceOverridesSurviveRebuildAndSpeciesStayIndependent` (specular off, transmission on, strength/colour, ground influence, wind direction/strength persist; recipe root/tip colours win) | Pass |
| Species presets and mixed species | same test: six library profiles are fresh independent copies; edited mixed species saves/reopens; `WG_TRAITS` and palette generated | Pass |
| Assembly reload across process restart | Reload within one process is covered by save/reopen tests; cross-process domain reload not separately automated | **Gap** |
| Dependency-scan save latency | No standalone timing probe beyond test durations observed; cleanup scans every project asset on retirement when candidates exist | **Measurement gap** |
| Storage-fault injection / disk full / permission faults | Not simulated | **Gap** |

## Visual Test Range evidence (B8/B9)

Full narrative: **[ASSESSMENT.md](visuals/test-range/ASSESSMENT.md)**. All images are actual Unity `Camera.Render` outputs from the saved sample cameras at 1600x900, not diagrams or offline approximations.

| Station | Evidence and result |
|---|---|
| 01 Density (64/128/256/512/1024) | [cameras/01_Density](visuals/test-range/cameras/01_Density), [analysis/01_Density sheet](visuals/test-range/contact_sheets/01_Density.png). Monotonic detail increase (green-gradient proxy 3.36→13.32). 512 gives near-continuous cover; 1024 diminishing gain. |
| 02 Species (6 presets + mixture) | [cameras/02_Species](visuals/test-range/cameras/02_Species), [species crop sheet](visuals/test-range/analysis/species_crop_sheet.png). Clear differences in height, width/silhouette and colour; dry yellow and tall reed distinct. |
| 03 Slopes and layers | [cameras/03_Slopes_and_layers](visuals/test-range/cameras/03_Slopes_and_layers). 0°, 25°, 45° vegetated; ~55°/70° bare as expected at 50° threshold; stacked decks both grassed with cast shadow, no floating roots seen. |
| 04 Placement/inheritance | [cameras/04_Placement_and_inheritance](visuals/test-range/cameras/04_Placement_and_inheritance). Paving strip excluded; green/brown albedo gradient and darker roots blend into ground. |
| 05 Wind shelter | 60-frame Play Mode sequences in [wind_motion](visuals/test-range/wind_motion), [metrics](visuals/test-range/analysis/wind_motion_metrics.csv), GIFs in [analysis](visuals/test-range/analysis). Sheltered frame-to-frame green-pixel motion MAE 2.55/255 vs 4.82/255 (about 47% lower). Root contact preserved in sampled frames. Real-time headset viewing not done. |
| 06 Interaction | Static reference pair in [cameras/06_Interaction_-_optional_SDK](visuals/test-range/cameras/06_Interaction_-_optional_SDK) identical without a driver. Optional scripts and field assets validated in separate VRCSDK 3.10.4 project; no in-client interaction or vehicle walk-through. |
| 07 Lighting | [cameras/07_Lighting](visuals/test-range/cameras/07_Lighting) plus same-patch sweep in [lighting_modes](visuals/test-range/lighting_modes) and [diff table](visuals/test-range/analysis/lighting_mode_differences.csv). Transmission: back-view luma +4.2%, 8.35% pixels >8/255, front identical. Specular: subtle at supplied cameras (mean 0.093/255, max +11/255, 0.62% >2/255); no unstable/overbright highlight. Shadows/root darkening consistent; surfaces opaque. |
| 08 LOD/canopy | 48-frame 8x100 m motion paths [lod_sequence](visuals/test-range/lod_sequence) and same-strip [canopy_comparison](visuals/test-range/canopy_comparison). No gross popping or colour seam in sampled frames; largest luma step at strip-end final frame, not an interior band. Canopy affects only a small distant area (0.13% pixels >8/255 at ground camera, ~1% elevated); visually continuous. Keep optional. |
| 09 Large coordinates | 16 supplied cameras in [cameras/09_Large_coordinates](visuals/test-range/cameras/09_Large_coordinates) plus same-patch sweep [precision_modes](visuals/test-range/precision_modes), zoom crops in [analysis](visuals/test-range/analysis). Mixed precision near-black defect found and fixed (commit `1de21b5`); after fix same-patch crop MAE 0.034/0.033/0.032/0.063 of 255 at 0/1k/10k/100k m. Relative projection preserves more subpixel detail at 10k/100k with no gross precision failure at supplied scale. |

## Benchmark evidence (B10–B12)

Full report: **[benchmarks/PERFORMANCE_REPORT.md](benchmarks/PERFORMANCE_REPORT.md)**.

- Raw per-run measurements are under `Validation/benchmarks/<config>/<workload>/`: `frames.csv` (10,800 data rows each), `geometry.csv`, `environment.txt`, `run_info.txt`, `player.log`.
- Aggregated statistics: `Validation/benchmarks/summary_all.csv`; geometry memory/declared capacity: `geometry_all.csv`; RenderDoc actual draw/submitted geometry: `renderdocs_metrics.csv` and `rendercapture_metrics_raw.json`.
- Hardware/runtime metadata per run is in `environment.txt`; player build records are in `build_info/`.
- No-grass baseline included in every run and subtracted by `Checks/summarize_benchmark.py` / the validation analysis.
- Mean FP32 grass CPU main-thread deltas: Camera 0.090 ms, Regional 0.097 ms, Baked 0.103 ms, Native 0.842 ms. Mean GPU whole-frame deltas: 0.110 / 0.118 / 0.161 / 0.180 ms.
- Precision matrix: Mixed / Relative / Mixed-relative show no reproducible gain over FP32 (mean Camera main delta +0.005..+0.008 ms; per-workload ranges include small negative and positive values). Keep experimental flags off by default.
- Actual RenderDoc submissions (Entry view): Camera 10–38 grass draws / 1.02–4.73M indices; Regional 12–40 draws / 1.24–4.81M; Baked 12–38 / 1.15–4.63M; Native 171–262 draws / 0.25–0.40M due to frustum culling. Camera/Regional/Baked submitted indices matched capacity; Native capacity vastly overstates actual submitted work while draw-call cost dominates.
- Exact hardware VS invocations were not exposed by RenderDoc API captures; submitted indexed geometry is reported instead. Static RGA counts are not treated as runtime performance.

## Optional VRChat integration evidence (B13) and limits

- Imported package and samples into a **separate** Unity 2022.3.22f1 project, initially with VRCSDK 3.7.5; upstream VRC Light Volumes 3.0.1 Udon scripts failed to compile because that SDK lacks `VRCCameraSettings`. Switching to VRCSDK 3.10.4 eliminated the compile errors.
- `GrassLightVolumes.Generate()` produced `Assets/WorldGrassGeneratedShaders/WorldGrass.shader` and `WorldGrassAggregate.shader`; both load, are supported, and have no shader compile error.
- `UdonSharpProgramAsset.CompileAllCsPrograms(true)` reports **0 errors**, and `AnyUdonSharpScriptHasError()` is false.
- Optional field utility created `Interaction A.renderTexture`, `Interaction B.renderTexture` and `Interaction Update.mat`.
- The sample initially failed when adding `WorldGrassInteraction` because its required paired `WorldGrassInteraction.asset` UdonSharpProgramAsset was absent; creating it beside the script and recompiling fixed the component add, producing a valid backing `UdonBehaviour`. The paired asset and stable metas are now committed in the sample.
- A test scene using the copied upstream Light Volumes Example's room/volume assets and a 6x6 m grass plot built via the authoring API; its material uses the generated Light Volumes shader and `WG_INTERACTION`/`WG_LV` mode keyword.
- **No VRChat world build, upload, in-client play, stereo/VR, mirror or vehicle interaction run was performed.** The user explicitly instructed to skip VRC world building entirely. These remain unverified release gates.

## Issue ledger

| ID | Classification | Status | Notes |
|---|---|---|---|
| I-01 | Significant packaging defect | **Fixed in `da07084`** | 38 missing package `.meta` files made GUIDs unstable across imports; generated via Unity and committed with baseline tests. |
| I-02 | Release blocker when mixed precision is enabled; significant renderer defect | **Fixed in `1de21b5`** | `WG_MIXED_PRECISION` produced near-black blades on D3D11 at every offset. Chained min16float tint math now evaluated in FP32 before one quantisation; GPU regression test passes at ratio 1.000. |
| I-03 | Significant optional-sample packaging defect | **Fixed in sample commit** | Interactive Grass sample omitted the UdonSharp program asset; component add crashed until asset created. Paired asset/metas added. |
| I-04 | Minor documentation staleness | **Fixed** | Acceptance/test/benchmark docs and README validation section updated with executed status and remaining gates. |
| I-05 | Minor visual limitation | **Open, non-blocking** | Specular highlights are very subtle at supplied Lighting camera geometry; no overbright/instability, no measurable cost saving when disabled. Needs artistic/grazing-angle decision. |
| I-06 | Optional dependency compatibility caveat | **Open / documented** | Upstream Light Volumes 3.0.1 requires VRCSDK 3.10.x in our test (3.7.5 lacks `VRCCameraSettings`); keep integration optional. |
| I-07 | Release gate / not tested | **Open** | VRChat world build/upload, client desktop, stereo/VR, mirrors, shadows in-client, multiplayer and vehicle interaction not validated; user skipped VRC build. |
| I-08 | Validation breadth gap | **Open** | Only one CPU/GPU tier, 1600x900, Gamma, Unity 2022.3.22f1 tested. Lower-end/AMD GPUs, other resolutions, Linear color and long sessions not benchmarked. |
| I-09 | Future scope | **Not started** | Brush painting/masks/exclusion volumes, live preview, canonical appearance recipe, new geometry families, flowers/seed heads, terrain integration, further BRDF work. |

## Reproducing the baseline checks

Offline suite from repository root:

```powershell
python -m unittest discover -s Checks -p 'check_*.py' -v
```

Unity Edit Mode normal tests in a clean Unity 2022.3 Built-in project with `com.unity.test-framework` 1.1.33 and the package in `testables`:

```powershell
$unity='Unity.exe'
& $unity -batchmode -projectPath '<clean-project>' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassLifecycleTests' -testResults '<out>.xml' -logFile '<out>.log'
& $unity -batchmode -projectPath '<clean-project>' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassSceneValidationTests' -testResults '<out>.xml' -logFile '<out>.log'
& $unity -batchmode -projectPath '<clean-project>' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassAuthoringLifecycleTests' -testResults '<out>.xml' -logFile '<out>.log'
& $unity -batchmode -projectPath '<clean-project>' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassRenderingRegressionTests' -testResults '<out>.xml' -logFile '<out>.log'
```

Explicit validation-harness tests (marked `[Explicit]` so normal test discovery does not rerun heavy captures):

```powershell
& $unity -batchmode -projectPath '<clean-project>' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.WorldGrassValidationRunnerTests.CaptureTestRange' -testResults '<out>.xml' -logFile '<out>.log'
# likewise CaptureLightingModes, CapturePrecisionModes, CaptureLodSequence, CaptureCanopyComparison, DiagnoseMixedPrecision
```

Benchmark scenes are prepared with `WorldGrass.Editor.Tests.WorldGrassBenchmarkRunner.PrepareBenchmarkScenes`; each precision player is built with `BuildBenchmarkPlayer` and environment variables `WG_CONFIG`, `WG_LABEL`, `WG_PLAYER_OUT`. The validation bootstrap and clean project are kept outside Git; only raw outputs and source harness are in the repository.

## What remains unimplemented / unverified

- VRChat world build and upload, in-client desktop/VR, mirror/stereo/shadow-in-client, multiplayer, vehicle-contact interaction and real Light Volumes runtime visuals (user skipped VRC world build; no credentials/headset session used).
- Exact hardware vertex-shader invocation counts for the grass draws (submitted indexed geometry and API draw counts captured instead).
- Cross-process assembly reload test and fault-injection storage tests.
- Lower-end GPU/other color-space/resolution benchmarking; artistic acceptance of specular and distant canopy in production-like scenes.
- All future-development items listed in the original brief.
