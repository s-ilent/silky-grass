# Test infrastructure

The Visual Test Range sample contains a saved `Silky Grass Test Range.unity` scene with ten stations, source meshes, materials, Grass System components and cameras. Import via Package Manager, open the scene and build the desired systems using the normal inspector. The optional Standalone Renderer Benchmark sample contains six separate saved workload scenes. No example menu or scene generation script is installed. Baked grass assets are not shipped; the fixtures are serialized source scenes. See the sample READMEs for setup and acceptance criteria. Earlier validation covered the v0.30.1 sample scenes in Unity 2022.3.22f1. Current package relocation still requires a new Unity run.

## Unity Edit Mode lifecycle tests

Use a disposable Unity 2022.3 Built-in test project with a supported graphics device (not `-nographics`). Install Unity Test Framework from Package Manager if not already installed. For package tests, add `"com.silent.silky-grass"` to the `testables` array in the project's `Packages/manifest.json` (preserve existing dependencies and testables). For an embedded package Unity may already discover its tests. Open Window > General > Test Runner, EditMode, run the `SilkyGrass.Editor.Tests` namespace. Import both samples first, or copy the source samples to `Assets/SilkyGrassSamples/TestRange` and `Assets/SilkyGrassSamples/RendererBenchmark` as in the validation project. Use pristine unbaked samples for scene-reference tests. The test assembly is Editor-only and marked as a test assembly. It does not enter the normal player build.

The original six lifecycle tests use real Unity scene and asset APIs:
- First build, save and reopen with valid generated sub-assets.
- Rebuild, save and retire the prior generation.
- Discard an unsaved rebuild and recover the saved generation.
- Remove Grass, save, retire and rebuild using the same container.
- Deliberately reject an invalid density and verify the previous output survives.
- Duplicate a component, refuse the original asset path, then build an independently owned container.

Each test uses an isolated GUID-named folder and tiny 1 m² mesh. Tests require clean open scenes, refuse Prefab Mode and skip on a null graphics device. They restore the previous saved scene setup when possible; if the original scene was untitled, a clean empty scene remains. Teardown removes only the fixture folder. Do not run these in a valuable project with external automation modifying scene state. Historical validation passed the original six lifecycle tests, nine extended authoring tests, three scene/storage tests and one GPU brightness regression. Three new appearance-recipe tests and the integrated suite still need execution in Unity.

Still pending: cross-process assembly reload, storage-fault injection, dependency-scan timings, actual build stripping, VRChat deployment (not yet tested), interaction and stereo/mirror cases. Keep those as explicit acceptance gates. The preexisting storage diagnostic remains available separately. The baseline includes the D3D11 mixed-precision tint fix. The appearance merge does not alter shader code.

## Planting preview

In the existing Density, Species and Placement stations, enable Planting preview before baking. Check that the preview updates after edits, including mask and exclusion changes. Check reduced-density sampling on the long LOD plots, disable the preview, change selection, and enter Play Mode. No scene objects or assets should be added. Compare root distribution with a normal bake; the static preview is not a final shading reference.

## Painted density

The Placement station includes a saved Painted density plot with an erased circular area and a small restored centre. Build or preview it, then paint and erase, change radius/strength, undo and redo, fill and clear, save/reopen, and discard edits. Verify the source assets remain unchanged, the brush releases Scene view input on Escape or leaving Placement, and the preview refreshes after each completed stroke. Verify that a completely cleared recipe does not replace a previous successful bake.
