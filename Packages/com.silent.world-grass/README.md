# World Grass

Opaque procedural grass for Unity 2022.3 Built-in Render Pipeline and PC VRChat. The normal renderer requires no runtime scripts. Player and vehicle interaction is optional.

## Plant grass

1. Replace the existing `Packages/com.silent.world-grass` folder with this package. Do not merge old package files or put `Checks` in Assets.
2. Save the scene. Select one or more ground mesh objects or their parents in the Hierarchy.
3. Choose **GameObject > World Grass > Create Patch from Selection** (also in Tools > World Grass). Save the Grass Patch asset under a name and location of your choice, such as `Assets/Ridge City/Grass/Roadside.asset`.
4. The patch opens in the Inspector. Set planting density, ground material filtering and the slope limit in **Placement**, and blade dimensions/colours in **Species**. Press **Build Grass**.
5. The result appears in the Scene view. Select **Appearance** to change live material settings without rebuilding. Save the scene.

The patch remembers its surfaces even after selection changes. Drag objects into the surface list or use the object picker; lock the Inspector if you want to add a selection from the Hierarchy. Select the generated grass and choose **GameObject > World Grass > Edit Grass Patch** to return to its asset. Alternatively select the asset in the Project window. The Scene view bounds option shows the selected planting and shelter mesh bounds, not a predicted blade placement preview.

Source geometry must have readable MeshFilter/MeshRenderer meshes in the saved active scene. Enable Read/Write in the model importer if needed. Terrain components are not supported directly; convert to meshes first. The ground is not altered. Do not transform generated grass; it uses world-space roots and baked bounds. Rebuild after source geometry or transform changes.

## Inspector

| Tab | What to edit |
|---|---|
| Placement | Surfaces, material-name filters, density, slope, clumping, source colour and normal inheritance |
| Species | Default grass, weighted additional species and material restrictions |
| Wind | Shelter meshes and exposure bake; optional interaction receiver |
| Appearance | Live colour, lighting, wind and detail controls; blade and canopy materials separately |
| Rendering | Renderer selection and distance bands; advanced allocation has a separate page |
| Output | Generated asset counts, scene selection and direct material selection |

Each editable bake setting has a tooltip. The build button is always above the tabs. Settings changes are flagged; changing a source mesh externally is not detected automatically. The ordinary material inspector uses the same grouped controls, including on older bakes. Base colours and dimensions belong to Species; other appearance settings can be edited live. The patch applies those edits to all its blade materials or all its canopy materials together. If using a distant canopy, use **Match blade settings** on its Appearance tab to keep common settings consistent.

### Grass coverage

New patches use 512 candidate blades/m², 16–34 mm default blade widths, 9–30 cm height and 0.20 density variation. These are intentionally denser than the original 128/m², 8–18 mm defaults. Actual root count depends on slope, material filters, thinning and surface area. To update an existing patch, use **Placement > Use dense grass defaults**, then rebuild and save. This changes only candidate density, default species widths and density variation; other species and settings are preserved. For sparse verges or very large scenes, lower density or use narrower blades. The three-million-root budget and all LOD/geometry limits are unchanged. Density is a geometry and memory cost, not a free quality slider. New bakes also inherit less ground colour at the base (0.65 instead of 0.85); old live material settings are retained on rebuild. Use a grass-coloured planting material or reduce ground colour influence if the source is a grey checkerboard.

### Species

Add additional species to a patch and select one to edit its dimensions, natural lean, wind response, base/tip colours and eligible materials. Weights divide the candidate density rather than adding blades. The default species is always eligible, unless its weight is zero. Material filters are comma-separated name fragments. Use **Assets > Create > World Grass > Species** to create a reusable preset, then choose **Add copy of preset** in a patch. Copies are editable independently; subsequent preset edits do not modify existing patches.

### Wind and lighting

The Wind tab contains its own persistent list of static shelter objects. Select only solid barriers such as buildings and walls; no physics colliders are needed. Sheltering is directional, and the live wind direction can change without rebuilding. Rebuild if obstacles move. The interaction field is optional; follow the Interactive Grass sample instructions to set up its shared controller and textures.

For Light Volumes, install upstream VRC Light Volumes 3.x, enable the receiver in Rendering and build. Use **Tools > World Grass > Utilities > Light Volumes > Generate or refresh shaders** after package upgrades. For existing grass, select a patch, generated scene hierarchy or materials and use the utility to enable/disable the receivers. Upstream scene stripping decides which lights are compiled. Light Volumes internal FP16 work is separate from this package.

### Specular highlights

New individual-blade bakes enable specular highlights by default. For existing grass, turn on **Appearance > Lighting > Specular highlights**; no rebake is required. Strength (0.8), perceptual roughness (0.48), and distant filtering (1) control a two-sided dielectric GGX highlight from the main light. Reflection is not tinted by grass albedo and always receives the main-light shadow. The optional transmission effect remains independently controlled. Roughness is clamped to 0.4–1 and the lobe broadens with decreasing projected blade detail. Reflection fades smoothly between the first and last LOD distances; it is not applied to the aggregate canopy. This vertex-sampled approximation deliberately avoids very sharp highlights and extra fragment work, but is not derivative-based specular antialiasing. Light Volumes remain diffuse/ambient only. There is no additional texture, render pass, or root data. Specular uses FP32 for the small GGX denominator and normalization even when mixed precision is enabled. See [shading notes](Documentation~/Specular.md).

### Transmission

In **Appearance > Lighting**, enable Transmission for the blades, then adjust strength, colour, distortion, power and shadow strength. The effect models main-light backlighting; it does not introduce transparency, new textures, or a new render pass. Default strength is 0.5 when enabled, with full scene shadow attenuation. Enable it on the canopy as well using **Match blade settings** in its Appearance tab if the patch has a distant canopy. Blade orientation distortion fades out near the canopy handoff; the canopy uses the orientation-independent lobe. Existing assets need no rebake. The new keyword is shared between vertex and fragment stages because they exchange a scalar interpolant. The default disabled variant retains the original shader path. This adaptation uses the Crispy Foliage transmission lobe as a reference, but does not port its full material BRDF, transmission map, ambient term, or additional-light/Light Volumes transmission. Light Volumes ambient sampling is unchanged. Regenerate optional Light Volumes shaders after upgrading.

## Asset ownership and rebuilding

A single named `.asset` holds the authoring recipe plus generated meshes, textures and materials as sub-assets. Scene object references are stored as GlobalObjectIds; saved scene identity is required to resolve them after reopening. The generated scene root contains only ordinary MeshRenderers and MeshFilters, with no required authoring/runtime behaviour.

Rebuild generates a replacement hierarchy and new sub-assets before retiring the previous output. **Save the scene after rebuilding**: the previous sub-assets remain until the new hierarchy has been saved, so discarding scene changes does not leave the last saved scene with missing meshes. If you reopen an earlier saved scene after discarding a rebuild, the patch may contain the newer recipe/output; rebuild again to reconcile. The editor reports when retirement is pending. Rebuild is not a Unity Undo operation; settings and reference edits use normal Undo. Do not share generated sub-assets with unrelated objects or other scenes, or put custom children inside the generated root. A patch's scene hierarchy is replaceable, not a stable external reference. Existing user assets or unrelated sub-assets are not automatically removed.

Live material settings are carried forward from the first blade/canopy material of each representation on rebuild; the patch's baked base colours and layout are regenerated. Edit the patch-wide materials to keep values consistent. Individual material overrides may be lost on rebuild.

Existing v0.4–0.23 generated grass remains render-compatible, but it has no saved patch recipe. To migrate, create a new patch using the original planting surfaces, reproduce the settings and verify the new result, then manually remove the old hierarchy and its old asset folder. No automatic legacy deletion is performed.

## Renderer comparison

In Rendering, choose a single production renderer (Camera-relative by default), or Compare backends to build several from identical roots. Only one blade group starts enabled. Use Output to select the grass root and switch groups in the Hierarchy. Choose only one production renderer and rebuild for shipping. The optional distant canopy is shared. Mixed precision and camera-relative projection remain independently opt-in in Appearance > Detail. The deformation shader code is unchanged from v0.23. Transmission and specular are independent, optional shading features. New bakes enable specular; existing materials retain their keyword state.

Comparison surfaces: **Tools > World Grass > Examples > Create Comparison Surfaces**. Save the scene, create a patch and enable the desired comparison backends. The standalone Renderer Benchmark sample is for profiling in a disposable Unity project, not VRChat upload scenes. See [Renderer notes](Documentation~/RendererNotes.md) for algorithms, data protocol and prior offline results. Menu paths and old baking instructions in those historical notes are superseded by this README.

## Editor API

`WorldGrass.Editor.WorldGrassBaker.Bake(IEnumerable<MeshFilter>, GrassSettings)` still returns the generated root. It creates a named patch under `Assets/Grass Patches`, retaining the exact mesh objects rather than expanding descendants. Sources must now belong to a saved active scene and have resolvable GlobalObjectIds. Use the patch inspector to edit or rebuild that recipe. Importers can still populate `GrassSettings.windOccluders`; the patch captures these separately from the serialized settings. No Ridge City-specific dependency is introduced.

## Validation

CPU numerical and source-contract tests are in `Checks`. The authoring update requires actual Unity import, rebuild, scene save/reopen and VRChat build validation. See [editor acceptance checklist](Documentation~/EditorAcceptance.md). No new GPU benchmarks are claimed.
