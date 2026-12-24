# World Grass

Opaque procedural grass for Unity 2022.3 Built-in Render Pipeline and PC VRChat. The normal renderer requires no runtime scripts. Player and vehicle interaction is optional.

## Plant grass

### From the scene (recommended)

1. Update `Packages/com.silent.world-grass`. Preserve existing Unity `.meta` files when updating an embedded package; do not put `Checks` in Assets.
2. Select your ground meshes, Terrain objects or their parents in the Hierarchy, then choose **GameObject > World Grass > Create Grass System**. Alternatively, add **World Grass > Grass System** to a ground object or an empty GameObject using Add Component. Adding it to a mesh, Terrain or their parent automatically assigns that object as a planting surface.
3. Edit the component's Placement, Species and Wind tabs. Add or remove scene objects directly in the lists. Save the scene before the first build so the component and source objects have persistent identities.
4. Press **Build Grass**, and choose a name and location for the generated data asset. For example, `Assets/Ridge City/Grass/Roadside.asset`. Later builds reuse that asset; no additional save dialog is needed.
5. Adjust lighting, wind and other material properties in **Appearance**, before or after building. Save the scene after rebuilding. Select the Grass System object in the Hierarchy whenever you want to edit its settings again.

The component stores the planting recipe and scene object references in the scene. Generated meshes, textures and materials are grouped in one named asset. Appearance settings edited through the Grass System inspector are stored in the recipe and applied to generated materials. The component has no runtime update or simulation and does not own the generated renderer hierarchy. A standard Unity build callback removes only the authoring component, not its GameObject or the rendered grass. VRChat upload stripping still needs a real SDK build test. Do not tag a planting surface EditorOnly just to remove this component.

Scene Grass Systems generate a dedicated child container with baked world-space geometry and bounds. Rebuilding an older scene-root bake migrates its output beneath the system. Standalone Grass Patch assets still create a scene root. Use **Output > Select grass in scene** to locate it, or select a generated object and choose **GameObject > World Grass > Edit Grass Patch** to return to the scene component. The generated asset also links back to the component. Keep the Grass System and generated child stationary after building; moving them is not a supported way to relocate world-space planting. Removing the component does not delete already built grass or its data. Use **Output > Remove Grass** first to remove only the generated hierarchy and release its resources after saving. If the component was already deleted, remove the generated root and save the scene, then use **Tools > World Grass > Clean Unused Grass Data**. There is no automatic migration of existing patch assets.

Duplicating a Grass System copies the recipe and references, not ownership of its data. Change the planting surfaces before building if you want a different area. The first build of a duplicate requires a new named asset; it cannot overwrite the original system. If you copied an entire scene, remove the copied generated root before building separate data for that scene. Generated assets remain private to their original system; do not reuse them in other scenes. Build from the active saved scene, not Prefab Mode or Play Mode. If a first build is discarded without saving the scene, the newly created data asset may remain in the Project; remove it manually only when you have confirmed it is unused.

### From a project asset

The original **GameObject > World Grass > Create Patch from Selection** workflow is still supported. Save the scene, select the ground objects, create and name the patch, then use its identical six-tab inspector to build. Older patches remain editable in the Project window. Both workflows use the same baker and renderer.

Planting sources can be readable MeshFilter/MeshRenderer meshes or Unity Terrain components with TerrainData in the active scene. Enable Read/Write for imported meshes if needed. The ground is not altered. Rebuild after source geometry or transform changes. The Scene view bounds option shows planting and shelter bounds, not predicted blade placement.

### Unity Terrain

- Select the Terrain object and create a Grass System, or add it to the planting surface list of an existing system. Mixed meshes and multiple Terrain tiles work in one system. A TerrainCollider is not required; no mesh conversion is needed.
- The baker uses the heightfield in world space, skips holes, rejects steep heightfield triangles and samples Unity's interpolated height and normal at each root. The grass is baked into the normal World Grass output, not Unity's built-in detail system.
- Optionally enter **Terrain layers** in Placement (comma-separated, case-insensitive layer asset name fragments, e.g. `Grass, Meadow`). The sum of matching painted layer weights controls the probability of planting. Leave blank for all layers. The existing material-name restrictions, including per-species restrictions, refer to the Terrain's material template, not its individual layers.
- Texture masks use normalized XZ coordinates across each Terrain tile. Painted density and exclusion boxes use world coordinates as usual. Vertex-colour placement masks are not supported on Terrain; use a texture mask or painted density instead.
- Ground colour inheritance blends diffuse Terrain Layer textures by their painted weights, with tiling, offset and diffuse remap. This approximates the built-in Terrain's diffuse colour, not custom terrain shader lighting or height-blended materials. Without usable layer textures, the configured root colour is used. Terrain normal maps are not sampled.
- Sculpting, painting, holes and layer texture changes mark the inspector estimate stale. Recheck sources explicitly to refresh the estimate and enabled planting preview; no automatic source scans run while editing. Rebuild to commit changes. The brush uses the full-resolution heightfield, rather than relying on Physics or colliders. The rendered terrain's visual LOD may differ slightly from the sampled surface.
- The candidate estimate is before masks and layer thinning. Auto placement storage selects a compact surface field for compatible large landscapes; see below. Full-resolution height/holes and, when needed, splat maps are read in the editor; high-resolution terrains may take longer to analyze or bake.
- Terrain layer filtering requires distant canopy off (the canopy can bridge masked gaps). Unity detail/tree density is not imported, and wind shelter sources remain meshes. Existing terrain details are not removed automatically.

### Procedural placement on large landscapes

Placement representation is automatic, not an artist-facing control. Existing small bakes keep the explicit-root baseline; large landscapes select the surface field. Detected stacked planting surfaces and field extent limits automatically select triangle records instead of failing the field bake. Both procedural representations work with imported meshes and Unity Terrain, opaque blades and custom/mixed species, use camera-relative carriers, and have no runtime C# or Udon dependency. Original explicit-root and surface-field shaders are unchanged.

**Surface field:** a dense XZ grid of local height planes, coverage, clump and inherited attributes. Automatic spacing starts at 0.25 m and increases as needed up to 2 m. Coverage and inherited attributes are cell-centre samples, and a single field sample can hold only one elevation. Field textures use 12 bytes per texel plus 4 for inherited colour/AO and 4 for material mixture IDs when enabled, plus a small species-weight table. A flat 600 × 600 m field uses about 88 MiB with colour at 0.25 m. Camera slot capacity is independent of world area; the existing 4-million candidate slot limit remains. No whole-world per-root data is allocated.

**Triangle records (benchmark prototype):** retain the exact piecewise planar planting surface, including stacked mesh geometry. The baker subdivides long triangles, samples surface attributes, and assigns compact work blocks of 16, 64 or 256 ranks to spatial tiles and bounded regions. Each record uses four RGBAFloat texels (64 bytes); a tile header/work reference uses RGFloat (8 bytes), or RGBAFloat fallback. The shader generates barycentric roots from stable triangle/rank IDs. LODs use the same root identities with 1:4:16 strides. Native Terrain uses its heightmap triangulation. Masks, paint, exclusions, colour, normals and orientation are sampled at triangle/subtriangle centres, not exact per-root evaluation: mask detail uses edges no longer than 0.5 m, textured colour/vertex data 1 m, other geometry 4 m. Very fine mask details can be missed. Procedural clump density and height variation are evaluated at the generated root. Work blocks scale with candidate density at a much lower rate than explicit roots; record count depends on subdivision and species. Dense uneven tile workloads can cause padded candidate work. This is not yet a measured performance win.

**A/B comparison:** select a Grass System or standalone Grass Patch, then choose **Tools > World Grass > Benchmarks > Placement > Surface Field** or **Triangle Records**, and rebuild. Use identical source surfaces, density, seed, species, visibility, appearance and camera path. The Output tab reports built placement; the Console reports texture payload, record/sample count, estimated world roots, camera slots and renderer count. Save the scene after rebuilding to retire the previous bake. Choose **Automatic** to restore normal selection. The menu also retains Explicit Roots (legacy baseline) for small comparison scenes. Overrides are serialized in the recipe and visible as an informational notice, but not editable in the normal Placement inspector.

Both procedural paths currently require the Camera rendering method and do not support baked wind shelter or experimental distant canopy. The reduced-density editor preview is illustrative, not a preview of the exact procedural root positions. Compare shader ISA, GPU timing and visual results in Unity/VRChat before changing the default policy. See `Validation/TRIANGLE_PLACEMENT.md` in the repository for the prototype layout and test plan.

## Inspector

| Tab | What to edit |
|---|---|
| Placement | Surfaces, material-name and Terrain Layer filters, density, slope, clumping, source colour and normal inheritance, masks and exclusions |
| Species | Default grass, weighted additional species and material restrictions |
| Wind | Shelter meshes and exposure bake; optional interaction receiver |
| Appearance | Live colour, lighting, wind and detail controls; blade and canopy materials separately |
| Rendering | Visibility distances and optional Light Volumes; Advanced contains renderer comparison, canopy and allocation |
| Output | Generated asset counts, scene selection and direct material selection |

Each editable bake setting has a tooltip. The build/rebuild button and status rows stay at fixed positions above the tabs, including when a recipe changes. Detailed notices appear below the editable controls. Source changes reported by Unity are checked after a short delay; use Recheck sources in Placement for unreported procedural edits. The material inspector and the Appearance page show flat Colour, Lighting, Wind and Detail sections in one scrollable list, including on older bakes. Dependent settings remain visible but disabled when their feature is off. Base colours and dimensions belong to Species; other appearance settings can be edited live. The patch applies those edits to all its blade materials or all its canopy materials together. If using a distant canopy, use **Match blade settings** on its Appearance tab to keep common settings consistent.

### Grass coverage

New patches use 512 candidate blades/m², 16–34 mm default blade widths, 9–30 cm height and 0.20 density variation. These are intentionally denser than the original 128/m², 8–18 mm defaults. Actual root count depends on slope, material filters, thinning, placement masks, exclusions and surface area. To update an existing patch, use **Placement > Use dense grass defaults**, then rebuild and save. This changes only candidate density, default species widths and density variation; other species and settings are preserved. For sparse verges, lower density or use narrower blades. The default three-million explicit-root budget applies to accepted roots; larger camera-rendered landscapes use procedural placement automatically. Density still affects the camera geometry budget, but field texture memory is independent of density. New bakes also inherit less ground colour at the base (0.65 instead of 0.85); old live material settings are retained on rebuild. Use a grass-coloured planting material or reduce ground colour influence if the source is a grey checkerboard.

### Species

Choose **Species > Add built-in preset…** to add a bundled editable profile. The six original ribbon-grass presets are below. Additional legacy plant families and thirteen authored flower and groundcover templates are available in the same menu; see [Flower library](Documentation~/FlowerLibrary.md) and [Custom plant templates](Documentation~/CustomPlantTemplates.md). Presets are recipe values, not generated project files.

| Preset | Height | Width | Relative weight |
|---|---:|---:|---:|
| Fine lawn | 4.5–12 cm | 6–14 mm | 1 |
| Lush meadow | 15–38 cm | 14–32 mm | 1 |
| Long verge grass | 25–60 cm | 10–26 mm | 0.55 |
| Broad sedge | 23–55 cm | 26–55 mm | 0.35 |
| Dry golden grass | 18–45 cm | 9–24 mm | 0.35 |
| Tall reed-like leaves | 50–95 cm | 18–40 mm | 0.15 |

These are artistic starting values, not botanically accurate models or visually validated presets. The six presets listed above use the tapered opaque blade geometry. Adding a preset does not change existing species, global density, or source references. To use only additional species, set Default grass's relative weight to zero; give the desired additional species a positive weight and disable other species as appropriate. If no species is eligible for a source material, no grass is planted there. Taller or broader species may require more conservative density and increase culling bounds.

Add additional species to a patch and select one to edit its dimensions, natural lean, wind response, base/tip colours and eligible materials. Weights divide the candidate density rather than adding blades. The default species is always eligible, unless its weight is zero. Material filters are comma-separated name fragments. Use **Assets > Create > World Grass > Species** to create a reusable preset, then choose **Add copy of preset** in a patch. Copies are editable independently; subsequent preset edits do not modify existing patches.

### Wind and lighting

The Wind tab contains its own persistent list of static shelter objects. Select only solid barriers such as buildings and walls; no physics colliders are needed. Sheltering is directional, and the live wind direction can change without rebuilding. Rebuild if obstacles move. The interaction field is optional; follow the Interactive Grass sample instructions to set up its shared controller and textures.

For Light Volumes, install upstream VRC Light Volumes 3.x, enable the receiver in Rendering and build. Use **Tools > World Grass > Utilities > Light Volumes > Generate or refresh shaders** after package upgrades. For existing grass, select a patch, generated scene hierarchy or materials and use the utility to enable/disable the receivers. Upstream scene stripping decides which lights are compiled. Light Volumes internal FP16 work is separate from this package.

### Specular highlights

New individual-blade bakes enable specular highlights by default. For existing grass, turn on **Appearance**, under **Lighting > Specular highlights**; no rebake is required. Strength (0.8), perceptual roughness (0.48), and distant filtering (1) control a two-sided dielectric GGX highlight from the main light. Reflection is not tinted by grass albedo and always receives the main-light shadow. The optional transmission effect remains independently controlled. Roughness is clamped to 0.4–1 and the lobe broadens with decreasing projected blade detail. Reflection fades smoothly between the first and last LOD distances; it is not applied to the aggregate canopy. This vertex-sampled approximation deliberately avoids very sharp highlights and extra fragment work, but is not derivative-based specular antialiasing. Light Volumes remain diffuse/ambient only. There is no additional texture, render pass, or root data. Specular uses FP32 for the small GGX denominator and normalization even when mixed precision is enabled. See [shading notes](Documentation~/Specular.md).

### Transmission

In the **Lighting** section of **Appearance**, enable Transmission for the blades, then adjust strength, colour, distortion, power and shadow strength. The effect models main-light backlighting; it does not introduce transparency, new textures, or a new render pass. Default strength is 0.5 when enabled, with full scene shadow attenuation. Enable it on the canopy as well using **Match blade settings** in its Appearance tab if the patch has a distant canopy. Blade orientation distortion fades out near the canopy handoff; the canopy uses the orientation-independent lobe. Existing assets need no rebake. The new keyword is shared between vertex and fragment stages because they exchange a scalar interpolant. The default disabled variant retains the original shader path. This adaptation uses the Crispy Foliage transmission lobe as a reference, but does not port its full material BRDF, transmission map, ambient term, or additional-light/Light Volumes transmission. Light Volumes ambient sampling is unchanged. Regenerate optional Light Volumes shaders after upgrading.

## Planting preview

Enable **Planting preview** in Placement to see static blades in the Scene view before building. The preview is sampled when enabled, or when you explicitly click **Recheck sources**. Editing marks it stale but does not restart sampling. Small patches use full candidate density; larger patches use a reduced-density sample with an 8,192-candidate cap (reduced further for whole-plant templates to keep the temporary mesh within 65,535 vertices). The preview status reports the sampling density and number of roots. Very large source meshes can still take time to inspect.

The preview uses the baker's placement rules but approximates the final blade colours, width variation and rest shape; it does not simulate final lighting, wind, interaction, LODs or canopy. To compare against a new recipe, hide the old generated hierarchy with Unity's Scene visibility control. The preview never changes that visibility itself. It creates no scene objects or permanent assets, and is released when disabled, the inspector closes, or Play Mode begins. Build Grass remains the explicit operation that creates the actual renderer.

## Paint and erase

In Placement → Painted density, choose **Paint** or **Erase**, then drag on the planting surfaces in the Scene view. Brush radius is in metres; strength controls how strongly each soft-edged stamp restores or removes density. Entering brush mode and committing strokes never rerun the estimate or preview. Enable Planting preview and click Recheck sources when you want to inspect changes. The brush caches its source picker for the session; leave and re-enter brush mode after changing source geometry. Escape exits; an unfinished stroke is cancelled. Alt navigation remains available. Each completed stroke is a single Undo operation. Fill mask restores the full painted density; Clear mask starts from zero. Both replace existing strokes and can be undone.

The saved recipe contains an ordered world-space mask (up to 4,096 stamps), not a modified source mesh or texture. Paint can restore only up to the density allowed by the original texture/vertex mask, slope, material filters and exclusions. The brush is spherical: nearby overlapping surfaces within its radius can also be affected. Stamps stay at their world positions when a surface moves. No additional runtime storage or sampling is needed. A fully cleared mask cannot be baked as an empty system; use Remove Grass to intentionally remove the previous bake. Distant canopy remains incompatible with painted density. Existing unpainted recipes may show Rebuild needed once because the serialized recipe gained brush fields.

## Placement masks and exclusion volumes

In Placement, set the mask source to **Texture** or **Vertex Colors**. Red scales the chance of planting each candidate (0 = none, 1 = unchanged). Enable Mask height to use green for height, interpolating between Minimum height scale and 1. Blue and alpha are unused. A texture uses UV0, tiling and offset; disable sRGB in its importer. Read/Write is not required. Sampling uses the existing temporary linear texture snapshot and its sample texture limit. Vertex colours are interpolated as linear data, independent of ground colour inheritance. All eligible source meshes must have the selected attribute.

Assign scene objects with Box Colliders in Exclusion volumes. Disabled colliders are supported and recommended for authoring-only boxes. The actual local box, including transform, center and size, excludes roots before the root offset. Show surface bounds displays these boxes in red. Exclusions affect roots, not blade tips extending beyond the box. Removing the reference never deletes the scene object. Rebuild to apply changes; masks and boxes add no runtime sampling or rendering passes. Distant canopy is not compatible with these controls because its convex hull footprints may bridge excluded areas. Estimates remain pre-mask and pre-exclusion; a fully excluded bake reports no roots and retains prior output (use Remove Grass to clear it intentionally).

## Asset ownership and rebuilding

A single named `.asset` groups generated meshes, textures and materials as sub-assets. For project-asset patches it also holds the editable recipe. For scene systems the recipe is serialized in the component, and the asset retains a snapshot of the last bake plus a stable scene-owner ID. The generated scene root contains only ordinary MeshRenderers and MeshFilters, with no required authoring/runtime behaviour.

Rebuild generates a replacement hierarchy and new sub-assets before retiring the previous output. **Save the scene after rebuilding**: the previous sub-assets remain until the new hierarchy has been saved, so discarding scene changes does not leave the last saved scene with missing meshes. For builds made in 0.28 or newer, opening a saved scene after discarding a rebuild restores the previous generation’s metadata and releases the unused replacement when reference checks pass. Older untracked generations may require a rebuild to reconcile. The editor reports when retirement is pending. Rebuild is not a Unity Undo operation; settings and reference edits use normal Undo. A patch's scene hierarchy is replaceable, not a stable external reference. Do not put custom children inside the generated root. Rebuild and Remove Grass reject ambiguous or modified output hierarchies. Previous resources are released only after the owning scene is saved and clean, with no detected references in loaded scenes, dirty assets or other sub-assets. Other saved project scenes/assets (including prefabs) that depend on the patch protect the whole file, because Unity's dependency database cannot identify individual sub-assets. Unknown references or failed checks defer cleanup. Dynamic string-based asset loading, external projects and old Unity Undo records are not inspectable; generated data is intended to remain private to its patch.

**Clean Unused Grass Data** checks existing pending retirements for loaded clean scenes and then lists unreferenced scene-managed data assets for confirmation. It moves only eligible whole assets to Trash, never standalone authoring patches, source meshes, species presets, or containers with untracked sub-assets. Save any deletions before running the command. Deleting an authoring component alone deliberately leaves its grass intact; this avoids surprising scene changes during Undo, duplication, or deserialization. No project-wide asset deletions happen automatically. A first bake whose scene link was discarded can reuse its exact owned data asset on the next build. The empty named data container remains linked after Remove Grass so the next build can reuse its path; its appearance recipe is retained even when the generated materials are removed.

Appearance settings edited in the Grass System or Grass Patch inspector are saved in the authoring recipe (separate blade and canopy profiles). They can be configured before building and survive removal, duplication and rebuilding. Older bakes without a profile take their initial values from the first material of each representation when rebuilt or removed. Base colours and geometry remain Species settings. Direct edits to generated material assets are local overrides, not recipe edits; rebuilding or reopening the owning scene can replace them. Use the Appearance tab for persistent changes. Save the scene to persist scene-based appearance edits.

Existing v0.4–0.23 generated grass remains render-compatible, but it has no saved patch recipe. To migrate, create a new patch using the original planting surfaces, reproduce the settings and verify the new result, then manually remove the old hierarchy and its old asset folder. No automatic legacy deletion is performed.

## Renderer comparison

Camera is the recommended renderer for ordinary grass systems. The Rendering tab shows the current renderer, Light Volumes and the three visibility distances. Expand Advanced to select a different renderer, compare backends, configure the experimental canopy or tune allocation. Existing non-default configurations are retained; opening the inspector never switches renderer or resets settings. Camera performed best overall in the six desktop workloads on the desktop validation system; see `Validation/PRODUCTION_DEFAULTS.md` in the repository. This is not a headset or low-end GPU result. Use Compare backends to build several from identical roots. Only one blade group starts enabled. Use Output to select the grass root and switch groups in the Hierarchy. Choose only one production renderer and rebuild for shipping. The optional distant canopy is shared. Mixed precision and camera-relative projection remain independently opt-in in the Detail section of Appearance. Transmission and specular are independent, optional shading features. New recipes enable specular and leave transmission, mixed precision, camera-relative projection and canopy off. Existing appearance recipes and legacy migration retain their settings.

Import the **Standalone Renderer Benchmark** sample for six saved comparison scenes. Each includes a Grass System configured for all four backends. Build the system and assign its rendered root to the benchmark runner. The standalone Renderer Benchmark sample is for profiling in a disposable Unity project, not VRChat upload scenes. See [Renderer notes](Documentation~/RendererNotes.md) for algorithms, data protocol and prior offline results. Menu paths and old baking instructions in those historical notes are superseded by this README.

## Editor API

`WorldGrass.Editor.WorldGrassBaker.Bake(IEnumerable<MeshFilter>, GrassSettings)` still returns the generated root. It creates a named patch under `Assets/Grass Patches`, retaining the exact mesh objects rather than expanding descendants. Sources must now belong to a saved active scene and have resolvable GlobalObjectIds. Use the patch inspector to edit or rebuild that recipe. Importers can still populate `GrassSettings.windOccluders`; the patch captures these separately from the serialized settings. No Ridge City-specific dependency is introduced. Public settings types keep their `WorldGrass.Editor` namespace but now live in the `WorldGrass.Authoring` assembly so the scene component can serialize them; external importer asmdefs that explicitly reference these types should also reference `WorldGrass.Authoring`.

## Test range

Import **Visual Test Range** in Package Manager and open `World Grass Test Range.unity`. The scene already contains ten stations, source meshes, grass recipes and fixed cameras. Build the Grass Systems you want to inspect with their normal inspector; baked output is not shipped. Core cases do not require VRCSDK. The optional Standalone Renderer Benchmark sample contains six separate saved scenes. No example generator or camera menu is required. See [test infrastructure](Documentation~/TestRange.md) for Unity Edit Mode lifecycle test setup and limitations.

## Validation

CPU numerical and source-contract tests are in `Checks`. The authoring update requires actual Unity import, rebuild, scene save/reopen and VRChat build validation. See [editor acceptance checklist](Documentation~/EditorAcceptance.md). No new GPU benchmarks are claimed.

### Troubleshooting asset storage

Version 0.28.1 saves generated sub-assets before verifying their import metadata. If the editor still reports a storage error, use **Tools > World Grass > Utilities > Test generated asset storage** for an isolated test of the same storage code. It creates and removes a uniquely named temporary asset. Check the Console for the result. Existing patches need no migration.

### Additional vegetation

The Species tab includes twelve presets: six original ribbon profiles and six new plant profiles (folded sedge, bunchgrass, golden seed heads, white and pink meadow flowers, and broadleaf groundcover). Select a geometry family for any additional species. For whole plants, width represents the overall spread rather than an individual leaf width. Flower / seed colour is independent of ground inheritance. The flower centre is a fixed golden accent.

Density counts **roots**, not individual leaves or petals. The additional species presets use small mixture weights suitable as starting points in a grass field. For pure beds set Default grass weight to zero and lower density: e.g. 32–64 plants/m² for small flowers, 20–40 plants/m² for broadleaf cover, then inspect the preview. Existing ribbon recipes retain their geometry.

Whole plants use opaque indexed templates, separate batches by geometry family, shared placement textures and the existing wind, lighting, masks, interactions and camera carriers. They retain their template at all distance bands while the existing density thinning reduces the number of roots. Aggregate canopy is not supported with whole-plant species. See `Documentation~/PlantGeometry.md` and the saved Test Range's Plant geometry station.

### Custom plant templates (preview)

Select **Custom** geometry in Species, assign or create a Plant Template asset, and provide ordinary readable Unity meshes (one to three LODs). Authored RGB vertex colours and alpha ground-colour weights are supported. The optional `.wgplant` interchange importer is useful for external procedural generators. See [Custom plant template specification](Documentation~/CustomPlantTemplates.md). Three starter Plant Lab imports are included in the Visual Test Range sample's `Custom Plants` folder. They are not the final flower collection. The original grass shader and shared shader includes are unchanged.
