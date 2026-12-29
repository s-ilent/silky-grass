# Custom plant template specification

Ordinary ribbon grass still uses `SilkyGrass.shader`, with the same shared includes, vertex layout and carrier capacity. Custom templates use `Silky Grass/Opaque Custom Plant` (or its generated Light Volumes counterpart), with no new grass shader keyword. The legacy built-in families continue to work. Both paths share the placement atlas, surface sampling, wind, masks, brush, interaction and existing distance bands. Custom plants use the same root thinning at distance; authored LOD meshes can have different connectivity. There is no independent per-organ wind, material texture/UV sampling, alpha cutout or custom shader assignment in this version.

## Blender/Unity workflow

1. Model an opaque plant at real scale. Apply transforms, triangulate, use one mesh/submesh and authored normals. Set the ground-level planting point to the local origin; in Unity the imported mesh must be Y-up. Optional additional meshes represent LOD 1 and LOD 2, with the same origin and scale.
2. Export FBX or another mesh format supported by Unity. Import the mesh with Read/Write enabled and normals imported (or calculated by Unity). Do not use a prefab transform to encode size/orientation: the raw Mesh is the input.
3. In a Grass System's Species tab, add a species, set Geometry to Custom, and click Create plant template. Assign the LOD 0 mesh and optionally the two lower-detail meshes in that asset's inspector. A missing LOD uses the most recent available mesh. The inspector displays validation, counts, capacity and a mesh preview. Reuse a template across species to share carriers.
4. Assign the template to a species. Use mesh dimensions sets initial height and diameter from the imported geometry; adjust the species ranges for variation. Set density and mixture weight appropriate to the plant's size, preview, then Build/Rebuild. For pure flower beds start substantially below the ribbon-grass density of 512 roots/m². Weight 0 disables a custom species without changing grass scatter or allocating its carrier/atlas attributes.

## Geometry contract

| Input | Convention |
|---|---|
| Positions | Local XYZ, +Y up; root at (0,0,0), geometry at or above ground (small numeric tolerance) |
| Normals | Finite nonzero vertex normals; transformed under nonuniform scaling and wind |
| Indices | One nonempty triangle submesh; valid indexed connectivity |
| Vertex count | 3–4095 vertices per LOD, after import and seam splitting |
| LODs | One required, two optional; must share root and fit within the height and radial extent of LOD 0 |
| Colour RGB | Authored pigmentation, interpreted as linear/working colour by default; optional sRGB conversion |
| Colour alpha | Ground-colour inheritance weight, 0 = none, 1 = material's configured ground influence; **not opacity** |
| Missing colours | Existing species root-to-tip tint and ground inheritance |
| UVs and materials | Not consumed; opaque material and lighting are provided by Silky Grass |

Height is max Y of LOD 0, spread is twice max horizontal radius. All LODs are normalized against those same dimensions, not against their own bounds; normal transformation accounts for the normalization. The mesh importer cannot infer intended botanical proportions; retain approximately the same silhouette and coverage across LODs. Optional artist-authored motion channels are deferred.

The requested capacity is reduced separately for each custom template, using the largest required per-LOD vertex footprint: `slots = capacity >> (2 * lod)`, `slots * vertexCount <= 65535`, power-of-two capacity at least 16. Ordinary ribbon and legacy-family capacity are unchanged. The current explicit carrier streams repeat the normalized positions (16 bytes), normals (12 bytes) and RGBA (16 bytes) per submitted custom vertex, in addition to the existing carrier attributes. This is a memory/performance tradeoff, not a recommendation to fill the 4095-vertex limit.

## Offline generator interchange

An optional `.sgplant` JSON ScriptedImporter creates the same `GrassPlantTemplate` asset plus one to three Mesh subassets. It uses the same validation, not a separate runtime renderer. Example:

```json
{"version":1,"colorsAreSRGB":false,"lods":[{"positions":[{"x":0,"y":0,"z":0},{"x":0.05,"y":0.1,"z":0},{"x":0,"y":0.2,"z":0}],"normals":[{"x":0,"y":0,"z":1},{"x":0,"y":0,"z":1},{"x":0,"y":0,"z":1}],"colors":[{"r":0.2,"g":0.5,"b":0.1,"a":0},{"r":0.3,"g":0.7,"b":0.2,"a":0},{"r":1,"g":0.1,"b":0.1,"a":0}],"indices":[0,1,2]}]}
```

Each LOD has `positions`, `normals`, `indices`, and optional `colors` (one entry per vertex). The format uses Unity coordinate/winding conventions, not glTF coordinates. Imported data should be edited in the JSON source or in the original generator; for direct mesh editing use an ordinary manually created template asset. The three sample `.sgplant` assets in `Samples~/TestRange/Custom Plants` come from the earlier Plant Lab procedural study, with X reflected and winding reversed during conversion from glTF. They are starter import fixtures, not the final botanical collection. They contain LOD 0 only and reuse it for lower bands. The original procedural recipe and recovered adapter are preserved in `Tools~/SamplePlants`. The checked-in fixtures are the authoritative import inputs; regeneration of the historical export is not required.

## Regression gate and remaining validation

`Checks~/grass_preview8_shader_sha256.json` records the exact original shader/include hashes. `Checks~/grass_unchanged_compile_results.csv` contains the identical baseline/current 30-configuration HLSL-to-SPIR-V matrix. `Checks~/custom_plant_compile_results.csv` covers 15 separate custom plant configurations. The compiler uses Unity interface shims and real LV3 includes; this is not Unity D3D11 driver code or a GPU performance benchmark. Unity tests exercise all four carriers, custom template identity, authored LODs, persistent recipes, disabled species buffer identity, rollback and rendered pigmentation. They require actual Unity 2022.3 testing. Aggregate canopy is still unavailable for enabled custom species. Old additional-species recipes may report a one-time stale state because of the new template reference field. Existing generated grass is not modified automatically.
