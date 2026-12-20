# World Grass 0.1.0

PC VRChat / Unity Built-in Render Pipeline, authored against the Unity 2022.3 API. Editor-only baker; the generated scene uses only MeshFilter, MeshRenderer, LODGroup and Transform. No Udon, compute shaders, geometry shaders, runtime C# scripts, colliders or network traffic. No external dependencies.

## Installation and use

1. Extract the ZIP into the Unity project root so `Packages/com.silent.world-grass/package.json` exists. Do not replace the project's existing `Packages/manifest.json`.
2. Select mesh ground objects (or parents containing them) in the active scene. Select only intended vegetation surfaces or fill **Material Filter** with comma-separated substrings of their material names. Empty means every upward-facing selected triangle. Do not select overlapping duplicate geometry or both day/night geometry copies.
3. Open **Tools > World Grass > Bake Selected Surfaces**. Adjust density, tile size, blade height/width, maximum slope and seed; click Bake.
4. The baker creates a new `World Grass (baked)` scene root and unique asset folder under `Assets/GeneratedGrass`. Save the scene. Materials expose root/tip colour, width, natural lean, wind direction, speed, amplitude, spatial frequency, flutter, ambient and diffuse wrap. Multi-select generated materials to edit them together.
5. Keep generated transforms at their baked world positions (identity rotations/scales). For a moved map, rebake. Delete an obsolete generated root and its associated asset folder yourself; repeated bakes never overwrite existing assets. Do not set Static Batching on the renderers.

## Design

- Deterministic, area-weighted scattering directly on selected triangles. Actual world surface area is used, not horizontal projected area. Upward-facing triangles pass the slope filter; mirrored transforms are handled. Ground must have readable mesh geometry in the editor. No physics rays or dependence on colliders.
- Horizontal 4 m cells and 4 m vertical slices by default, supporting slopes and stacked surfaces without sharing placement rows. Each spatial patch may contain up to 1024 blades; overflow is split into additional patches, never silently dropped. Power-of-two capacity buckets limit padding on thin verges. 16×16-cell atlas regions, grouped by page and capacity; each contains a sparse cell-to-row lookup and a compact row atlas. Each region/page/bucket has its own material, shared by its patch renderers. Mesh templates are shared across the entire bake by capacity and LOD.
- Each placement is four binary16 values: local x/y/z and blade height; eight bytes before padding. RGBAHalf is a data texture, not a color image. No color conversion, mipmaps, filtering or block compression. The cell lookup is RGBA32 with an 8-bit row index and occupancy flag. A shader reads the renderer's world pivot to resolve its patch; no serialized property blocks or arbitrary instance IDs needed. No per-frame matrix array submission. Unity performs camera culling and instancing normally (actual batch counts depend on camera/material/LOD/engine).
- LOD0: 7 vertices / 5 triangles per blade, full density. LOD1: 5 vertices / 3 triangles, every second blade. LOD2: 3 vertices / 1 triangle, every fourth blade. All use identical stable placement, random orientation, width and wind phases for surviving blades. Unity screen-relative LOD thresholds are .22/.09/.04 by default; they are not literal distances, and respect global LOD bias. Hard LOD transitions, no alpha or dither. Empty slots collapse to degenerate triangles. Capacity buckets reduce but do not eliminate their vertex cost.
- Root-anchored quadratic bend, coherent world-space travelling gust plus per-blade flutter, tapered opaque ribbons, two-sided wrapped directional diffuse, global SH ambient, built-in fog and shadow receive. No ForwardAdd, lightmap, probe sampling per instance, or texture sampling in the fragment shader. Shadow caster uses the same deformation, optional on near LOD only (off by default). Camera depth participation may depend on Unity/VRChat's depth rendering path and cast-shadow setting.
- Stereo and instancing macros included. Native camera rendering avoids local-player-head culling, so remote camera/mirror view visibility is not tied to that head. Actual stereo, mirrors, shader compilation and instancing still need validation inside Unity/VRChat.

## Ridge City

Select roadside lawns, embankments and grassy strips via source submesh material names, rather than blanket scattering the city. If the master importer combines different surfaces under one material, supply dedicated placement meshes or expose the grass material's source triangles. Keep the generated foliage separate from imported geometry. Default size/density assumes Unity units are metres; adjust for the imported map scale.

`WorldGrass.Editor.WorldGrassBaker.Bake(IEnumerable<MeshFilter>, GrassSettings)` is a public editor entry point that can be called after a map import. It creates scene objects and separate assets, not ScriptedImporter sub-assets; do not call it inside `OnImportAsset` in this revision. No dependency on Falcom or Ridge Racer code.

## Validation status / known limitations

Source reviewed; independent packing, LOD index and geometry/bounds checks are included in the delivery. Unity and VRChat were not available in the build environment, so this is an initial prototype, not a compiled or benchmarked release. Verify material variants, shader data sampling, native GPU instancing in Frame Debugger, single-pass stereo, mirrors, photos, shadow/depth behavior, and cost before publishing. Test 100k, 500k, and 1M baked blades with representative visible areas; record GPU time, render thread time, actual draw calls and active LOD counts. No promised FPS or draw-call count.

Further work: unified appearance profile across region materials, vertex-color/texture density masks, optional terrain tint, more refined distance transitions, importer-driven regeneration, potential explicit instanced backend if native renderer overhead proves excessive. No mobile/Quest compatibility claim.
