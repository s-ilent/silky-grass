# Renderer and source architecture

Silky Grass is a Unity Built-in Render Pipeline package for PC worlds. Its production renderer uses camera-relative vertex pulling: editor-generated ordinary mesh renderers submit indexed carrier geometry, and vertex shaders reconstruct roots and plant shapes from compact world-space data. Normal rendering uses no runtime scripts, Udon placement, compute dispatch or Unity GPU instancing. The optional interactive sample is separate.

## Data flow

1. `Runtime/Authoring/SilkyGrassAuthoring.cs` stores the scene recipe and source references; `Runtime/Settings` defines serializable settings and material appearance. `Editor/Authoring` manages ownership, build stripping, replacement and cleanup.
2. `Editor/Placement/GrassSourceAnalysis.cs`, `GrassSurfaceSampler.cs` and `GrassTerrainSource.cs` analyze meshes and native Terrain. Masking, exclusions and painting are in the same folder. `Editor/Baking/SilkyGrassBaker.Build.cs` coordinates the bake.
3. Automatic placement selects surface fields when supported and triangle records for overlapping or unsuitable surfaces. Explicit roots remain for unsupported procedural features and comparison backends. `Editor/Placement/GrassSurfaceField*.cs` contains grid planning, rasterization, sparse staging, compression and texture export; `GrassTrianglePlacement.cs` contains triangle subdivision, records and allocation. `Editor/Baking/SilkyGrassBaker.Scatter.cs` provides explicit scatter and editor preview.
4. `Editor/Dispatch` contains the camera work allocation, LOD windows, sparse work tables, species pairing, spatial partitions and capacity planner. `Editor/Baking/SilkyGrassBaker.Field.cs` and `.Triangles.cs` produce the corresponding materials and carriers. `.Buffers.cs` contains mesh construction; `GrassCarrierCache.cs` manages reusable immutable ribbon carriers. These editor assets are not runtime controllers.
5. `Shaders/GrassData.cginc`, `GrassField.cginc` and `GrassTriangles.cginc` decode the placement representations. The logical grid or triangle/rank identity is independent of texture atlas compaction. `GrassCommon.cginc` provides shared geometry and deformation. The five ShaderLab files declare their forward and ShadowCaster passes; each `*Program.cginc` holds the corresponding shared vertex and pass-specific output logic. Thin `*Shadow.cginc` adapters select the shadow output. `GrassLighting.cginc` and `GrassScreenShadows.cginc` provide lighting and screen-shadow sampling. Shadow geometry uses the same placement and deformation as the forward pass, while omitting forward lighting.
6. `Editor/Lighting/GrassGroundLightmap.cs` constructs atlas addresses, not duplicate lightmaps. `GrassLightVolumes.cs` optionally writes shader wrappers when the external receiver library is installed. Normal grass imports without it.

## Source map

| Location | Responsibility |
|---|---|
| `Editor/Inspector` | Inspector sections, appearance editing, brush tools, source preview |
| `Editor/Plants` | Species presets, mixture library, native and custom plant geometry, `.sgplant` importer |
| `Runtime/Plants` | Serialized template data contract |
| `Editor/Comparison` | Retained benchmark and distant aggregate controls |
| `Editor/Interaction` | Optional interaction asset tools |
| `Editor/Flower Library` | Checked-in authored plant data and importer metadata |
| `Tests/Editor` | Unity lifecycle, rendering and scene regression tests |
| `Checks~` | CPU references and source contracts, outside Unity import |
| `Tools~` | Optional source asset generation and analysis |
| `Validation~` | Historical measurements and engineering ledger |

## Extending the system

For a new plant, prefer an ordinary template asset or `.sgplant` file rather than editing the renderer. See [custom plant templates](CustomPlantTemplates.md) for winding, dimensions, normals, colours and LOD requirements, and [flower library sources](../Tools~/FlowerLibrary/README.md) for the native brush pipeline. For built-in presets, extend `Editor/Plants` using existing serialized settings and template contracts.

For a new placement or shader feature, follow the existing data producer and consumer together: keep serialized property and keyword compatibility, verify exact integer texture protocols and quantization, preserve world-space root IDs, and test the matching forward and shadow paths. Prefer feature-specialized variants so ordinary grass does not pay for optional features. Compare storage, submitted geometry, draw counts and compiler output before changing production defaults. Preserve script-free rendering and conservative saved culling bounds.

The shared program files are the authoritative editable source, not generated code. Change vertex/deformation logic there and update the corresponding handwritten pass pragmas only as needed. Refresh optional Light Volumes shaders in Unity after changing shader declarations. See [development and tests](Development.md) and the [engineering ledger](../Validation~/ArchitectureLedger.md) for validation and open feature parity work.
