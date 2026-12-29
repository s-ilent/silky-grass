# Development and tests

The repository root is the Unity package root. Use Unity 2022.3 LTS, Built-in Render Pipeline, and a clean disposable project. In Package Manager select Add package from disk and choose `package.json`. The package's Unity virtual asset path is `Packages/com.silent.silky-grass`; do not confuse that with its repository-relative path. Keep asset metadata and assembly names stable.

## Offline checks

From the repository root, use Python 3 and NumPy (the flower rendering tools also use Pillow):

```sh
python -m pip install -r 'Tools~/FlowerLibrary/requirements.txt'
python -m unittest discover -s 'Checks~' -p 'check_*.py'
```

The suite covers placement math, packing, source contracts, storage, dispatch, template geometry and shader pass structure. It is not a substitute for Unity import or GPU testing. Some optional compiler studies use standalone DXC and an AMD LLPC toolchain with Unity interface stubs; see `Checks~/specular_compile/README.md` and the historical harnesses under `Validation~/benchmarks`. These are not dependencies of the package or normal offline checks.

## Unity validation

Enable Unity Test Framework in the disposable project, add `com.silent.silky-grass` to the project's `Packages/manifest.json` `testables` array, and run the package EditMode tests in Window > General > Test Runner. For command-line execution, use the installed Unity editor with `-batchmode -projectPath <test-project> -runTests -testPlatform EditMode -testResults <results.xml> -logFile <unity.log>`. Use a graphics-capable session; rendering and storage tests need an active graphics device. Do not run destructive lifecycle tests in a production scene.

Import the Test Range sample from Package Manager, save the scene, build a Grass System, change Appearance, paint and rebuild, save again, and verify generated asset cleanup. Test mesh and Terrain planting, sparse and dense fields, stacked surfaces, custom plants, inherited lightmaps, shadow/depth and MSAA. Import Renderer Benchmark only for standalone comparison. Compare frame times, draw calls and actual built bundle size with grass enabled and disabled. Optional SDK/Light Volumes, stereo, mirrors and VRChat upload need separate qualification. See [Test range](TestRange.md) and [Performance](Performance.md).

## Generation audit

| Tool or process | Input and output | Required? |
|---|---|---|
| Unity `.sgplant` importer | Checked-in JSON templates → Unity mesh and template subassets | Normal automatic import; no external tools |
| Grass baker and carrier cache | Scene recipe/surfaces → scene hierarchy and generated project assets | Normal editor operation |
| Optional Light Volumes generator | Checked-in shader declarations + installed LV 3.x → wrappers in `Assets/SilkyGrassGeneratedShaders` | Only if enabling optional LV support |
| Interaction asset tools | Editor setup → optional interaction resources | Only for optional interaction sample |
| Flower recipes | Authored Node recipes and pinned modeller source, Python refinement stages → 13 checked-in `.sgplant` files | Only when editing procedural library source |
| Historical sample plant recipe | Original Plant Lab recipe and recovered adapter → historical imported fixtures | Reference only; exact original export not yet reproduced |
| Preview/render/comparison scripts | Existing templates or historical Git revisions → images/metrics | Optional analysis |

The former shadow-pass generator has been removed. All five base shaders and shared program includes are checked in and importable directly. The SVG icon source is in `Documentation~/SilkyGrass.svg`; the required PNG is checked in under `Editor/Branding`. Saved sample scenes are checked in. No external build pipeline is necessary. For reproducible plant commands, see [Flower library tools](../Tools~/FlowerLibrary/README.md).

Before submitting changes, preserve `.meta` files, run the offline checks and the relevant Unity tests, document changes in the changelog, and avoid committing temporary generated output or machine-specific paths. Historical evidence is separated under `Validation~`. Project-owned code and documentation are distributed under the MIT License. Preserve the license and applicable third-party notices when distributing copies or modifications. Historical comparison tools use the current repository’s rewritten Git references.
