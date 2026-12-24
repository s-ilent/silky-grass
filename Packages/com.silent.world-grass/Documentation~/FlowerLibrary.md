# Flower library 01 (preview 10)

Four new custom templates are available under **Species → Add built-in preset…** in the existing Grass System inspector. They use ordinary `.wgplant` importer assets in `Editor/Flower Library`, the same public format available to any modeller, not hardcoded shader geometry. They are data-only; do not need to import a sample. Adding a preset creates an independent species recipe, sharing its template asset, and does not change existing density or weights. Set default grass weight to zero for a pure bed. Adjust height and spread as required.

| Species | Height / spread (metres) | Vertices LOD 0/1/2 | Triangles LOD 0/1/2 | Starting pure-bed density (roots/m²) |
|---|---|---|---|---|
| Field Poppy | .312 / .141 | 269/99/77 | 352/96/70 | 36 |
| Baby Blue Eyes | .130 / .084 | 343/185/120 | 400/168/106 | 90 |
| Common Daisy | .111 / .082 | 352/225/107 | 388/208/86 | 115 |
| Meadow Buttercup | .242 / .098 | 323/186/138 | 374/170/122 | 64 |

These densities are authoring starting points, not benchmark results. The relatively detailed near meshes prioritize recognisable shape; they are not the final performance-selected variants. Default mixture weights remain low for scattered flowers in ordinary grass. Pigment is linear vertex RGB; foliage has a little ground-colour influence while blooms have none. The actual flower shapes and all three LODs are generated offline from Plant Lab's native surface primitives. Generation and inspection source live in `Tools/FlowerLibrary` at repository root. No runtime dependency on Plant Lab, Three.js or the modelling recipe.

Inspect by adding the four presets to a Grass System, enabling planting preview and building. Use the existing saved test range plots if desired. The new Unity integration test loads the actual package templates, checks the decreasing LOD counts and bakes a mixed custom field. It must still be executed in Unity. Offline inspection is static mesh geometry, not a simulation of the material or wind. No shader, runtime, baker, root-placement or carrier change is made in this release.
