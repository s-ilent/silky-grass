<p align="center">
  <img src="Documentation~/SilkyGrass.svg" width="120" alt="Silky Grass logo">
</p>

<h1 align="center">Silky Grass</h1>

<p align="center"><strong>Real-time procedural grass and groundcover for Unity and VRChat.</strong></p>

Silky Grass is a vegetation authoring and rendering system for the Built-in Render Pipeline. Plant dense, animated grass on existing meshes or Unity Terrain, mix species, paint individual planting areas, and bake the result into ordinary Unity scene objects.

It was designed around the constraints of PC VRChat worlds: convincing grass without adding a runtime C# simulation, an Udon placement system, or a conventional GPU-instancing dependency to the renderer.

> **Development preview:** intended for PC world creators using Unity 2022.3 LTS. Standalone desktop rendering and offline shader checks have been exercised; the current preview still needs full VRChat upload, headset, mirror and target-hardware validation. Android/Quest, URP and HDRP are not supported targets.

## Features

- **Plant on your existing world.** Use mesh surfaces, Unity Terrain, or both. Restrict planting by material, terrain layer, slope, texture mask, vertex colour or blocker models.
- **Paint and compose.** Paint or erase global density and individual species; combine grasses, flowers and groundcover. Start from bundled editable presets or import your own opaque plant mesh templates.
- **Geometry, not transparent grass cards.** Opaque tapered blades and whole-plant geometry, with wind animation, distance-based detail, optional specular highlights and transmission.
- **Lighting integration.** Ground-colour inheritance, existing lightmap references and realtime shadow/depth passes. Optional VRC Light Volumes 3.x receiver support.
- **Compact world data.** Procedural placement fields, compressed textures, sparse storage for disconnected planting areas and reusable carrier meshes reduce the need to store individual blades.
- **A scene-first workflow.** Edit a Grass System component, preview planting, build a named data asset, and adjust appearance. Rebuild in place and save your scene.

## Installation

Use Unity 2022.3 LTS with the Built-in Render Pipeline. Extract or clone the repository, then choose **Window > Package Manager > + > Add package from disk** and select the root `package.json`. Alternatively embed the complete package directory as `Packages/com.silent.silky-grass` in the Unity project. Keep the `.meta` files intact. The repository root is the UPM package root; `Packages/com.silent.silky-grass` remains its virtual asset path in Unity. To install directly from GitHub, choose **Add package from git URL** and enter:

```text
https://github.com/s-ilent/silky-grass.git
```

 No external asset-generation step is required.

The core package does not require the VRChat SDK. The optional interactive grass sample requires the Worlds SDK and UdonSharp; Light Volumes support requires a compatible upstream installation.

## Plant your first field

1. Select your ground meshes or Terrain in the Hierarchy.
2. Choose **GameObject → Silky Grass → Create Grass System**.
3. Choose density, placement filters and species; save the scene.
4. Click **Build Grass** and choose the generated data asset location.
5. Edit **Appearance** and save the scene. Rebuild after changing planting geometry or bake settings.

The generated grass stays in your scene as ordinary renderers. Keep the Grass System and its baked hierarchy stationary; move the original planting surfaces and rebuild if you need to relocate grass.

See [Getting started](Documentation~/Getting-Started.md) for the complete first-bake workflow.

## How it works

Instead of allocating a full mesh for every blade in the world, Silky Grass stores surface information in textures and reconstructs vegetation in the vertex shader. Large, indexed carrier meshes cover the visible area around the camera. Distance bands control geometry density, and plant positions remain stable while the camera moves.

Most compatible surfaces use compact height/coverage fields with procedurally generated roots. Stacked or otherwise unsuitable surfaces can use triangle records. Disconnected planting areas can use sparse texture atlases; dense fields keep the normal lookup path. Legacy explicit-root and comparison backends exist for special cases but are not the recommended production renderer.

No runtime script is needed for normal grass rendering. The optional interaction sample is separate.

## Performance

Silky Grass is designed to trade vertex work for a small number of renderer submissions and compact baked data. Results depend on visibility distance, density, plant complexity, shadows and hardware. The earlier desktop benchmark measured the camera-relative approach favourably compared with the conventional instanced comparison backend; it is not a benchmark of every current preview feature.

See [Performance and benchmark methodology](Documentation~/Performance.md) for numbers, assumptions and current limitations.

## Documentation

- [Getting started](Documentation~/Getting-Started.md)
- [Detailed package manual](Documentation~/Reference.md)
- [Custom plant templates](Documentation~/CustomPlantTemplates.md)
- [Flower library](Documentation~/FlowerLibrary.md)
- [Planting mixtures](Documentation~/PlantingMixtures.md)
- [Developer architecture](Documentation~/Architecture.md)
- [Development and tests](Documentation~/Development.md)
- [Historical renderer notes](Validation~/RendererHistory.md)
- [Performance and validation](Documentation~/Performance.md)

Import the **Silky Grass Visual Test Range** sample through Unity's Package Manager to explore features and configurations on supplied scenes. Use the **Renderer Benchmark** sample only for standalone benchmarking, not in a VRChat world.

## Feedback

When reporting a problem, include your Unity and Worlds SDK versions (if applicable), graphics API, GPU, the grass settings and a minimal reproduction. Screenshots and the Unity Console's bake/storage diagnostics are useful. For performance issues, compare the same camera and scene with grass enabled and disabled.

## License

Silky Grass is available under the [MIT License](LICENSE.md). Third-party components and source-derived assets retain their respective license and attribution notices; see [Third Party Notices](Third%20Party%20Notices/README.md).
