# World Grass 0.2.0 — comparative prototype

PC VRChat / Unity 2022.3 Built-in Render Pipeline. No runtime assemblies, Udon, compute shaders, custom render textures or indirect draws. This replaces the v0.1 package, not its generated assets. Delete or disable old generated grass and rebake. **Experimental: Unity compilation and VRChat rendering are not verified.**

## Setup

1. Extract the archive into the Unity project root (the package goes into `Packages/com.silent.world-grass`). Replace an existing copy of that package rather than merging files. Do not copy the `Checks` directory into Assets.
2. Select readable MeshFilter/MeshRenderer planting surfaces (or their parents). Open **Tools > World Grass > Bake Selected Surfaces**. Filter submesh material names with comma-separated substrings if desired. Terrain objects are not directly supported; convert to mesh first.
3. Choose Camera (default), Native, Regional and/or Baked. Choose **Enable all comparison backends** for a controlled test. Bake. Only the first selected backend is active initially. Each mode is an ordinary GameObject hierarchy; toggle exactly one mode at a time in the editor. Delete unused comparison hierarchies and rebake with only the chosen mode for shipping. Generated assets live in a unique `Assets/GeneratedGrass/Grass_*` folder; old bakes are not automatically deleted.
4. Leave generated objects at their baked world transforms. Data is world-space; moving/scaling the root or its children invalidates placement and/or bounds. Re-bake to relocate. All shaders are opaque, double-sided, ZWrite On, with no alpha test. Grass receives main directional shadows, but does not cast shadows or supply a ShadowCaster/depth-texture pass. Built-in ForwardBase only; no Light Volumes or additional per-pixel light passes yet.
5. Edit appearance parameters on generated materials consistently across modes. Width range, natural lean, root/height bounds, atlas metadata and distances are bake-owned and deliberately hidden. Changing those requires rebaking. The wind controls and capped width compensation fit the baked conservative bounds.

Public editor API: `WorldGrass.Editor.WorldGrassBaker.Bake(IEnumerable<MeshFilter>, GrassSettings)` returns the generated root. It expects sources in the active scene. No Ridge Racer-specific dependencies. Meshes must be readable and upward-facing, with world-space area sampling and configurable slope limit. For overlapping plant surfaces, select only intended meshes. Placement is deterministic for unchanged source hierarchy/triangle order and seed; modifying geometry or repartitioning can change IDs. The random shuffle + strided LOD subset is stable, not blue noise.

## Backends

| Mode | Submission | Selection | Geometry |
|---|---|---|---|
| Camera | Global carriers, split by LOD and 16-bit index capacity | Baked conservative camera-cell lists, runtime block/frustum and root distance checks | Indexed vertex pulling |
| Native | Shared mesh/material per spatial grid page, native MeshRenderers | Unity frustum culling, shader distance/LOD and side-plane checks | Indexed vertex pulling, automatic instancing eligible |
| Regional | Camera carriers per non-empty XZ region | Unity coarse bounds plus regional camera-cell lists | Indexed vertex pulling |
| Baked | Spatially combined meshes | Unity coarse bounds, shader root distance/LOD | CPU-baked rest geometry, vertex wind and width deformation |

All modes use the same root order and decoded quantized positions, blade hash, wind, topology and density decisions. The baked control still computes shape parameters for shared lighting and width adjustment; it isolates the removal of placement lookups and rest-shape reconstruction, not all possible procedural ALU. Native batches use each object's center translation to locate its block within a shared 8x8x8 tile-region/page lookup; no MPBs or custom runtime scripts. Native mode has three topology carriers per block and no CPU-side distance culling; compare its overhead before optimizing. Actual automatic instancing must be confirmed in Frame Debugger. Camera and Regional fixed carriers still submit their maximum list capacity, even when slots are empty. Each rejected blade collapses to a finite offscreen degenerate triangle; no NaN dependence. No directional list or occlusion bake.

## Data protocol

- Spatial block: up to `capacity` roots (power of two, 16–1024). Tile XZ size and independent vertical slice size; multiple pages per tile. The vertical slice preserves overlapping surfaces.
- Root atlas: two linear RGBA32 texels (8 bytes) per root: little-endian uint16 local X,Y,Z and height. Exact `Texture2D.Load`, no filtering, mipmaps or lossy compression. Roots are contiguous; no unused root records between blocks. Atlas row padding not counted in raw payload.
- Block header: two RGBAFloat texels (32 bytes): origin.xyz / root start and root count. Integer values exactly representable within enforced limits.
- Camera lists: one RGBAFloat header (offset, count) per camera cell; packed references after headers, four block IDs per RGBAFloat texel (4 bytes per reference). Separate per-LOD tables. The baker compares minimum and maximum XZ rectangle distances to each LOD annulus, conservatively including crossing blocks. Runtime exclusive per-root LOD ownership prevents double drawing. Camera cell bounds and LOD distances are bake-owned. `maxLookupEntries` limits logical entries + headers per table, not overall memory.
- Native map: 512 RGBAFloat texels per 8x8x8 region/page. 0 empty, blockID+1 valid.
- Texture assets are deliberately CPU-readable for reliable editor serialization pending Unity build validation; raw GPU payload is not a claim about total Unity memory. For shipping, inspect actual memory and build stripping.
- Carriers: 16-bit indexed position/UV meshes. Explicit slot attribute avoids dependency on mesh vertex order. For default 256 slots per block, near geometry has 1792 vertices/1280 triangles per native instance; mid 320 vertices/192 triangles, far 48 vertices/16 triangles. Camera carriers are split at 65535 vertices, so not exactly three draws. Bounds include maximum permitted wind, natural lean, height, and up to 4x width.

## LOD and VR policy

Defaults: 12/24/48 m horizontal distance, 7/5/3 vertices, 100/25/6.25% nominal density. Each block uses stable rank strides 1/4/16; small partial blocks may have higher relative density. Non-surviving blades shrink before the boundary; surviving blade width changes continuously, with capped compensation. Topology switches at band boundaries and can still pop. Far fade shrinks all remaining widths. Horizontal distance is deliberate for the first spatial model; grass on a different floor can still consume candidate processing. True 3D LOD and screen-space coverage LOD are future comparative experiments.

Placement reference is the stereo center in ordinary VR, VRC documented mirror camera position in mirrors, and VRC photo camera position in photo modes 1/2; screenshot/other cameras fall back to Unity camera. Geometry identity and LOD use this reference, while projection and conservative side-plane rejection use the actual rendering eye. Camera combinations and stereo shader variants require real VRChat validation. VRChat shader globals: https://creators.vrchat.com/worlds/udon/vrc-graphics/vrchat-shader-globals/ .

## Comparison workflow

Use **Tools > World Grass > Create Comparison Surfaces**, then bake selected root with all backends. Includes 32m dense meadow, narrow verges, sloping bank and overlapping elevated planting surface. Camera waypoints printed to console. Compare identical view, resolution, MSAA, wind, materials and one backend active. Keep baked control optional on large maps; its memory can be substantial. Disable VSync and use a GPU-bound capture for isolated profiling. Record GPU draw/pass duration, vertex invocations, input primitives, fragment invocations, total render-thread time, batches and actual GPU memory. Unity Frame Debugger can check material grouping and instancing, and RenderDoc or vendor profilers can inspect the standalone Unity player. No automated GPU timing is included; no measurements claimed. For VRChat check both eyes, mirror, photo camera, scene bounds, shader variants and movement across camera cell/LOD boundaries. The baker prints root count, block count, per-backend renderer counts, unique carrier vertices/indices and camera lookup texels.

## Validation

`python Checks/check_layout.py` independently tests the data/math protocol (root packing, camera list inclusion, list packing, native grid negative coordinates, topology, LOD ownership and width continuity, deformation bounds). It does not execute C# or HLSL and cannot substitute for Unity tests. All seven checks pass in the development container. No Unity editor, DX shader compiler or VRChat GPU runtime was available there.

## Next experiments

Measure fixed-capacity rejection against native/regional culling, then choose the production backend. Optimize metadata fetches and carrier format only after identifying the bottleneck. Add clump-based variation, inherited surface colour/normal/occlusion, better wind fields, projected-width LOD and optional Light Volumes support. Aggregate distant grass, cast shadows and interaction are deferred, not implicit features of this release. No geometry or tessellation shader paths are included in this first modern comparison.
