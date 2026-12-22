# World Grass v0.30.1 validation — test ledger

Status: in progress. Phases 1 and the executable portion of Phase 2 have completed. Visual captures, standalone benchmarks, optional VRCSDK/Light Volumes tests and final production-default recommendations remain pending.

## Environment

- Repository: `WorldGrass` at commit `04b1ae7` (based on tag `v0.30.1`, `2d8ee6c`).
- Unity: 2022.3.22f1 Built-in Render Pipeline, clean project at `validation-project/Unity2022Clean`.
- Project color space: Gamma. Quality level at test time: Ultra (index 5). Graphics API: Direct3D 11.0 (level 11.1).
- No VRCSDK, UdonSharp or Light Volumes packages installed in the baseline project.
- Samples imported by copying `Samples~/TestRange` and `Samples~/RendererBenchmark` to `Assets/WorldGrassSamples/`.

## Executed evidence

| ID | Check | Result | Evidence |
|---|---|---|---|
| B1 | Offline suite: `python -m unittest discover -s Checks -p "check_*.py" -v` | Pass: 164/164 | `validation-project/offline_tests.txt` |
| B2 | Package import and compilation in Unity 2022.3.22f1 | Pass: exit 0, no C# or shader compilation failures | `validation-project/import1.log` |
| B3 | Existing Unity Edit Mode lifecycle tests | Pass: 6/6 | `validation-project/editmode_existing.xml` |
| B4 | Baseline scene/reference tests (new) | Pass: 3/3 | `validation-project/editmode_baseline.xml` |
| B5 | Extended authoring/lifecycle tests (new) | Pass: 9/9 | `validation-project/editmode_extended2.xml` |
| B6 | Generated asset storage smoke test | Pass: RGBA16 UNorm path, material/mesh/texture sub-assets survive import, temporary asset removed | Included in B4 |

### Baseline scene results (B4)

- World Grass Test Range opened with 40 Grass System components, 44 supplied cameras, exactly one initially enabled camera, and 7 species-configured systems. All serialized objects, source meshes, renderers, materials, cameras and scene references resolved. Each system had a valid surface list, readable source meshes, and no active build blocker after saving.
- All six Renderer Benchmark scenes opened without missing scripts or references. Each has one Grass System configured for all four backends, optional canopy and interaction disabled, three assigned benchmark views, one enabled benchmark camera, and an unassigned grass root as shipped.
- No package scripts or shaders failed to compile in the clean baseline project.

### Extended Unity test coverage (B5)

Fixture: isolated GUID-named folder, 1 m² readable mesh, 32 blades/m² deterministic bake.

| Test | What was exercised | Result |
|---|---|---|
| `FirstBuildAndReopen` (existing suite) | First bake, save, reopen, valid grouped sub-assets and output | Pass |
| `RebuildSaveAndRetire` (existing suite) | Rebuild, save, retire previous generation | Pass |
| `DiscardRebuildRecoversSavedGeneration` (existing suite) | Rebuild without save, discard/reopen, restore saved generation | Pass |
| `RemoveAndRebuild` (existing suite) | Remove grass, save, rebuild using the same data container | Pass |
| `FailedRebuildPreservesPreviousOutput` (existing suite) | Invalid density throws; previous output and metadata survive | Pass |
| `DuplicateCannotOverwriteOriginalAsset` (existing suite) | Duplicate component refuses original asset path; separate asset succeeds | Pass |
| `RepeatedRebuildsRetainThenReleaseOnlyObsoleteGenerations` | Three rebuilds before save retain old sub-assets; one save retires only obsolete generations, no extra sub-assets | Pass |
| `RebuildCancellationAtEveryStagePreservesPreviousOutput` | Cancellation at planting, organising, packing, Camera renderer build, and saving stages preserves old root/assets and metadata | Pass |
| `FirstBuildCancellationLeavesNoAssetOrOutput` | Cancellation during first bake leaves no container, generated root or pending sub-assets | Pass |
| `RemoveGrassDiscardRestoresSavedGeneration` | Remove Grass then discard without saving restores the saved generation and output | Pass |
| `DuplicateSceneProtectsOriginalAssetsAndBuildsIndependentData` | Duplicating scene refuses overwrite of original asset; after removing copied root, separate asset builds; original scene still resolves | Pass |
| `ExternalClosedScenePrefabAndLoadedReferencesProtectGrassData` | Closed saved scene, saved prefab and loaded component references defer retirement; cleanup succeeds after all references are removed | Pass |
| `DuplicateComponentRequiresIndependentBuildAndUndoRestoresState` | Duplicate component refuses original asset; density and species Undo/Redo work; deleting authoring component leaves rendering intact and Undo restores ownership | Pass |
| `LiveAppearanceOverridesSurviveRebuildAndSpeciesStayIndependent` | Specular off, transmission on, transmission strength/colour, ground influence, wind direction/strength survive rebuild; recipe root/tip colours win; bundled species profiles are independent copies; mixed-species bake persists across reopen | Pass |
| `UnusedSceneAssetIsEligibleForTrashOnlyWhenUnreferenced` | Deleting component alone preserves rendered root; deleting root, saving and checking unreferenced container permits Trash | Pass |
| `TestRangeSceneResolvesAllSerializedReferences` | See B4 | Pass |
| `EveryBenchmarkSceneResolvesReferencesAndConfiguration` | See B4 | Pass |
| `GeneratedAssetStorageSmokeTest` | See B6 | Pass |

## Issues

| ID | Classification | Status | Description |
|---|---|---|---|
| P1 | Significant packaging defect (fixed) | Resolved in `da07084` | The v0.30.1 archive omitted Unity `.meta` files for almost all package scripts, shaders, asmdefs, folders and notices (38 assets). Unity regenerated them on import, proving GUIDs were not repository-stable. All generated package metas and the new test meta were committed. The two GUIDs referenced directly by shipped sample scenes (WorldGrassAuthoring and WorldGrassBenchmark) were already present, so no scene references were broken by this omission. |
| P2 | Minor documentation defect (open) | Pending | `Documentation~/EditorAcceptance.md` still titles the checklist `0.29.0` while package is v0.30.1; `Documentation~/TestRange.md` and `EditorAcceptance.md` still state tests have not been executed in Unity. Update after validation sprint. |
| P3 | Environment blocker | Open | Further Unity batch invocations required for Phase 3 visual capture and Phase 4 benchmark builds were rejected by the tool approval layer after the capture runner was added, before execution. Only a no-project Unity version check ran. No rendered images or benchmark data exist yet. |

## Outstanding validation required

- Phase 2: real assembly reload across Unity process restart; measure Full Project dependency scan time during save after rebuild (normal saves with no retired data skip the scan); storage-fault injection and disk-full/permission failure reproduction; player build stripping test.
- Phase 3: bake all 40 Test Range systems, render all 44 supplied cameras at common resolution, capture wind/interaction motion, inspect each station and recording findings.
- Phase 4: bake six benchmark scenes, assign grass roots, build standalone Development Player with Frame Timing Stats, run FP32 matrix for all workloads and backends, then precision/relative/projection and lighting combinations; collect draw calls/submitted geometry with GPU capture if available; analyze results.
- Phase 5: install compatible VRChat Worlds SDK for Unity 2022.3 and upstream VRC Light Volumes 3.x in a separate project; test Udon interaction, LV shader generation, world build/upload, stripping, desktop/stereo/mirror/shadow/vehicle paths. No VR headset, VRChat account/build credentials or real multiplayer environment are currently available in the validation scope.
- Phase 6: evidence-based production defaults and release readiness classification are blocked on Phases 3–5 measurements.

## Reproduction commands

Offline suite (repository root):

```powershell
python -m unittest discover -s Checks -p 'check_*.py' -v
```

Unity Edit Mode tests (clean project; replace paths as needed):

```powershell
& 'Unity.exe' -batchmode -projectPath 'validation-project\Unity2022Clean' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassLifecycleTests' -testResults '...\editmode_existing.xml' -logFile '...\editmode_existing.log'
& 'Unity.exe' -batchmode -projectPath 'validation-project\Unity2022Clean' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassSceneValidationTests' -testResults '...\editmode_baseline.xml' -logFile '...\editmode_baseline.log'
& 'Unity.exe' -batchmode -projectPath 'validation-project\Unity2022Clean' -runTests -testPlatform EditMode -testFilter 'WorldGrass.Editor.Tests.GrassAuthoringLifecycleTests' -testResults '...\editmode_extended2.xml' -logFile '...\editmode_extended2.log'
```

The clean validation project embeds the package by junction at `Packages/com.silent.world-grass` and adds `com.unity.test-framework` 1.1.33 with `com.silent.world-grass` in `testables`.
