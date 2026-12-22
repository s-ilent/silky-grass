# Test infrastructure (0.30.1)

The Visual Test Range sample contains a saved `World Grass Test Range.unity` scene with nine stations, source meshes, materials, Grass System components and cameras. Import via Package Manager, open the scene and build the desired systems using the normal inspector. The optional Standalone Renderer Benchmark sample contains six separate saved workload scenes. No example menu or scene generation script is installed. Baked grass assets are not shipped; the fixtures are serialized source scenes. See the sample READMEs for setup and acceptance criteria. The scene YAML and asset references were checked offline, not imported in Unity in this environment.

## Unity Edit Mode lifecycle tests

Use a disposable Unity 2022.3 Built-in test project with a supported graphics device (not `-nographics`). Install Unity Test Framework from Package Manager if not already installed. For package tests, add `"com.silent.world-grass"` to the `testables` array in the project's `Packages/manifest.json` (preserve existing dependencies and testables). For an embedded package Unity may already discover its tests. Open Window > General > Test Runner, EditMode, run `WorldGrass.Editor.Tests.GrassLifecycleTests`. The test assembly is Editor-only and marked as a test assembly. It does not enter the normal player build.

Six tests use real Unity scene and asset APIs:
- First build, save and reopen with valid generated sub-assets.
- Rebuild, save and retire the prior generation.
- Discard an unsaved rebuild and recover the saved generation.
- Remove Grass, save, retire and rebuild using the same container.
- Deliberately reject an invalid density and verify the previous output survives.
- Duplicate a component, refuse the original asset path, then build an independently owned container.

Each test uses an isolated GUID-named folder and tiny 1 m² mesh. Tests require clean open scenes, refuse Prefab Mode and skip on a null graphics device. They restore the previous saved scene setup when possible; if the original scene was untitled, a clean empty scene remains. Teardown removes only the fixture folder. Do not run these in a valuable project with external automation modifying scene state. Test code is included but has not been executed in Unity in the development environment.

Still pending: cancellation at every bake stage, closed-scene/prefab reference protection, assembly reload, scene duplication, storage faults, actual build stripping, authoring Undo, VRChat upload, interaction and stereo/mirror cases. Keep those as explicit acceptance gates. The preexisting storage diagnostic remains available separately. Core shaders are unchanged.
