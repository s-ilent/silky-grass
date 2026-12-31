# Editor acceptance checklist

Run in a disposable Unity 2022.3 Built-in project first. Earlier validation covered the v0.30.1 desktop baseline; rerun these checks for the integrated appearance preview.

- Import the package and verify clean C# and shader compilation (including optional generated Light Volumes shader variants).
- Create example surfaces; save the scene; create a Grass Patch via the Hierarchy context menu. Confirm all six tabs fit a normal and narrow Inspector, in light/dark skins, and tooltips appear. Build action stays above tabs. Try Undo on density, species, and surface-reference edits.
- Confirm source mesh bounds are drawn only while the inspector's Show Bounds option is enabled. Change Hierarchy selection and reopen the asset; source/shelter references should persist. Test child mesh inclusion and a missing source reference. A non-readable source should give an actionable error.
- Add and edit a species preset and copy it into two patches. Verify copying does not link subsequent edits. Build mixed species and compare against v0.23 with the same settings.
- Inspect the Project asset: generated meshes, textures and materials should be sub-assets of the selected named Grass Patch; verify one active rendering backend and no required scene authoring component. Verify patch-wide material changes affect every applicable material; verify independent canopy settings and matching action.
- Rebuild after changing density. Before scene save, old sub-assets should still exist. Save the scene, wait for the normal editor delay call, verify only current generated assets remain and scene still renders after reopening. Repeat rebuild and discard scene changes instead; the prior saved grass must still render and rebuilding must reconcile the patch. Confirm failures before commit preserve old output, and no unrelated assets are touched. Repeated rebuild without scene save may temporarily retain earlier generations.
- Test generated root moved into a hierarchy with unrelated meshes/components and duplicate scene usage; rebuild should refuse ambiguous ownership. Keep custom objects outside generated roots. Reference the patch from a saved closed scene or prefab: pending retirement must be retained. Remove that reference, save and reopen the owner scene or choose Check previous data; cleanup should now complete.
- Rebuild with each renderer and optional canopy, switch Light Volumes receiver modes, toggle interaction and precision options, and confirm old v0.23 grass continues to render with the new material inspector. Run the existing benchmark sample if desired.
- Build a PC player / VRChat test world. Verify sub-asset mesh/material/texture references survive the build and the editor-only authoring asset does not require a runtime behaviour. Test stereo, shadows and mirrors.

## Transmission

- With Transmission off, compare against v0.24 in the same scene. Enable it in Appearance > Lighting and orbit around a directional light; the backlit side should brighten, while the grass remains opaque. Compare both sides of a single blade, including in stereo and mirrors.
- Adjust shadow strength between zero and one under a building; diffuse shadows must remain unchanged. Test coloured sunlight, orthographic Scene view, and mixed-precision/relative geometry variants.
- Enable the distant canopy, use Match blade settings and traverse the far transition. Check for distracting brightness changes; individual blade normals and aggregate geometry are not identical.
- Rebuild and reopen the patch, verify colour, strength and keyword persist. Try an older material, generated Light Volumes shaders, and multi-material editing.

## Coverage and specular

- Create a new patch on the same test plane using the old and new defaults (128 vs 512 candidates/m²). Compare top-down and eye-height views, both sides of blade planes, root colour, silhouette and GPU frame time. Use Placement > Use dense grass defaults on an older patch; verify other settings survive rebuild. Save/reopen.
- Switch specular off/on in Appearance > Lighting. Orbit the main light: highlights should be untinted, appear on the viewing side, respond to roughness, and be absent in full shadow. Check front/back illumination separately from Transmission. Test combined transmission and specular, FP16 and camera-relative projection.
- Test stereo, mirrors, orthographic editor view and 12–48 m default LOD transitions. Distant highlights should broaden/fade rather than flashing; the aggregate canopy must not acquire a glossy sheet. Check shader variant stripping in a real VRChat build.

## Scene component authoring

- Add Silky Grass > Grass System directly to a ground mesh, a parent with child meshes, and an empty object. Verify sensible source defaults, all six tabs, direct scene object fields, and Undo for changes. Use Create Grass System with one or multiple selected surfaces. Verify scene settings survive domain reload, scene save/reopen and Undo. A new unsaved component should explain why it cannot build yet.
- Build from a saved scene, choose a data path once, and rebuild without a new asset dialog. Check output asset and scene navigation in both directions. Verify only the source recipe is stored in the component; live materials and generated textures/meshes are still grouped in the asset. Rebuild, save, reopen; then test discard instead of save. Previous saved scene grass must remain valid. For generations built in 0.28, the saved generation must be restored automatically after reopening. Test cancellation/failure and retained prior output.
- Duplicate a Grass System in the same scene, change its sources and build. Verify a new named asset is required and no original data is changed. Save As a scene and verify the copied rendered root must be removed before an independent build. Remove the authoring component and confirm the existing output remains. Test missing source/occluder references, prefab instances, additive scenes (only the active scene builds), and disabled Play Mode/Prefab Mode builds.
- Select a Grass System and exercise Light Volumes, interaction and format-specialization utilities. Confirm they affect the system's own materials, not the source ground or another system's data. Verify stale/shared asset ownership is rejected.
- Standard player build: confirm the `GrassAuthoringBuildStrip` callback removes just SilkyGrassAuthoring while preserving the host object, children and rendered grass. In Play Mode the component remains inert. Separately build and upload a VRChat test world to confirm SDK stripping and retained renderer asset references. No SDK dependency is required by the new authoring assembly.

## Generated data cleanup

- Build, save, rebuild three times without saving. Verify all previous resources survive until the scene is saved; after saving, only the latest generation should remain unless references block cleanup.
- Rebuild twice, discard scene edits, reopen. Verify saved meshes/materials render, the inspector shows the saved generation's stats, and unused newer sub-assets are removed. Repeat for Remove Grass then discard. For a v0.27 legacy untracked generation, rebuilding is the safe recovery fallback.
- Use Output > Remove Grass, save, and check that the source meshes, component settings and named data asset survive while generated meshes/textures/materials are removed. Rebuild reuses that path; live appearance overrides are reset after removal.
- Duplicate a component; no original resources should be overwritten. Delete only the component and Undo: the renderer and data must survive. Delete both component and generated root, save, and run Tools > Silky Grass > Clean Unused Grass Data. Verify the confirmation lists only unused scene-managed assets and can be cancelled. Confirm the eligible asset is moved to Trash. Standalone recipes, source assets, shared assets and containers with untracked sub-assets remain.
- Create a closed saved scene, prefab or material with a reference to any sub-asset. Confirm retirement and whole-container cleanup both refuse deletion. Test an unsaved material reference, a custom script field, and a missing script in the owner scene. Clear references and save before retrying.
- Add an unrelated empty child, renderer/material or component to a generated hierarchy; rebuilding or removing must refuse to destroy it. Move custom objects out, or delete the generated output manually after review.
- Cancel the first bake, and separately discard the first successful bake without saving the scene. Confirm cancellation cleans its temporary data, and a subsequent build after discard reuses the exact owner asset instead of accumulating another. Test the clean-unused command for abandoned first-bake assets.
- Open the owner scene additively, save it while another scene is active, and confirm no unrelated scene output is changed. Open a different scene that references retired assets and verify those references are retained.

## Asset storage hotfix (0.28.1)

- Tools > Silky Grass > Utilities > Test generated asset storage runs a small real Unity API check, including the root texture format, mesh/material sub-assets, reimport, and stored texture reference and payload. It creates and deletes a uniquely named test asset, not a real patch. Inspect the Console for the result.
- Retry the scene build that previously reported `Could not store generated asset: roots`. Verify the old hierarchy survives any failure, the new output appears only after the asset is saved, and the root texture is a sub-asset. Save and reopen. Test both compact root formats. If storage still fails, the new exception reports the destination, type, asset path, persistence and sub-asset state.

## Flat material controls, fixed header and bundled species (0.29.0)

- Build and save a patch and then type a multi-digit density value without clicking away, drag a clumping slider, and edit species dimensions using the keyboard. Repeat on a previously dirty recipe. The status should change to Rebuild needed without moving the Build/Rebuild button or any controls in the active tab. Values must not lose keyboard focus or revert. Test both scene and standalone patch inspectors at narrow and wide Inspector widths, and after Undo/Redo. The action remains above the tabs in normal Inspector scrolling; it is not a floating toolbar.
- Test a blocked build (unsaved scene, missing source), then correct the blocker; the button becomes enabled without relocating. Test a failed bake and cancellation; the error/cleanup notices must not move the header. Save after rebuilding and confirm old resources retire as before.
- Select a grass material directly and via Appearance. All applicable public controls appear under Colour, Lighting, Wind and Detail with no material tabs. Toggle transmission and specular on/off, including multiple materials with mixed values. Their related properties remain in place, enabled only when applicable. Verify Light Volumes mode changes still update its shader keywords. Rebuild and confirm live settings persist.
- Add each built-in preset through Species > Add built-in preset…; verify it is independently editable and adds no project files. Undo the insertion, redo it, save/reopen the scene, and build again. Test with default grass weight zero and one positive preset weight; check material filters and mixtures. Test user-created Species assets using the existing copy button as well. Preset appearance and performance need artistic testing.

### Source changes and build estimates

- Select a Grass System in a saved scene. Placement shows eligible triangle area, expected candidate roots before thinning, and unpadded placement texture payload. Increase density or scale a source and verify the estimate changes; material-name, species and slope rejection must reduce eligible area.
- Build and save. Move/rotate a surface or its parent, edit a mesh (including same-bounds vertex edits), change inherited material/texture values or move an enabled wind occluder. After the edit settles, the fixed Status row should report Rebuild needed. Undo and verify the previous fingerprint is restored.
- Rebuild, then discard scene changes. The saved generation must retain its original fingerprint and output. Old bakes without a fingerprint require one rebuild to establish a baseline.
- The inspector checks after editor change notifications, with a short debounce, and provides Recheck sources in Placement for procedural edits not reported by Unity. No automatic rebake occurs. Source analysis scans the selected system's meshes and relevant texture content; very large meshes or textures may make this check noticeably slower. Runtime changes and GPU-only texture mutations that do not change Unity's asset/content hashes are not covered.
- Candidate counts are expectations, not exact accepted root counts or a hard upper bound. The baker rounds per triangle and thins clumps. Placement payload includes root and per-root attribute formats, but excludes atlas padding, block headers, lookup tables, palettes, materials, geometry, CPU copies and transient bake allocations. A candidate-budget warning is advisory; the baker's actual safety checks still apply.

### Production rendering controls (0.31.0-preview.4)

- On a new Grass System and standalone Grass Patch, open Rendering. Camera is identified as recommended; Light Volumes and the three distances are directly editable. Advanced is initially closed. Opening or closing it must not change serialized settings or require a rebuild.
- Expand Advanced. Change backend to Native, Regional, Baked or Compare backends. Collapse and reopen Advanced, switch tabs, save/reopen and verify the selected backend (including a partial comparison mask) is preserved and identified in the ordinary view. The comparison sample scenes must retain all four backends.
- Toggle the experimental canopy; its controls remain in place and are disabled when off. Its enabled state is indicated even with Advanced closed. All allocation controls remain available. Verify typing distance values does not move the fixed Build/Rebuild header.
- Existing non-default settings, including precision choices in Appearance, must remain unchanged on package update or inspector selection. No rebake is required solely for this UI change.

### Shadow/depth regression (preview.19)

- For each placement backend, inspect the Frame Debugger with a camera requesting `DepthTextureMode.Depth`; the camera depth should contain animated blades, not the undeformed carrier meshes. Check custom plants, mixed species, and the optional distant canopy.
- Enable Cast realtime shadows and rebuild; confirm directional, spot and point lights cast the deformed silhouette. Disable and rebuild, confirming realtime casting is disabled; check camera depth separately. Compare forward coverage and depth across LOD boundaries, with wind and interaction, and in stereo and mirrors.
- Compare GPU frame timing with casting enabled and disabled; repeat with multiple cascades. Shadow rendering adds work and cannot cast blades outside the viewer's placement radius. Regenerate optional Light Volumes shaders.

### Play Mode appearance tuning

- Build and save a scene grass system. Enter Play Mode with a runtime object moved into DontDestroyOnLoad and referenced by an object in the scene. Select the grass system and adjust blade lighting, transmission, wind and other live appearance settings, including toggles. Verify the live materials respond without GlobalObjectId resolution warnings or MarkSceneDirty exceptions. Repeat for a prefab instance and with domain reload disabled. Re-select the system during Play Mode. Build, paint and source-reference controls must not be offered until Edit Mode returns.
- Select an unbuilt system and a linked copy without generated output. Neither should expose another system's generated materials. Exit Play Mode and confirm ordinary ownership verification, placement editing, build and save/reopen still work. Live material editing retains Unity's existing shared-asset semantics; the scene recipe is not saved during Play Mode.

### Optional scene Light Probes

- Use a realtime-GI day/night fixture with a reference Standard-material sphere, scene Light Probes, and no inherited baked ground lightmaps or replacement Light Volumes. Compare grass with Receive scene Light Probes off/on (rebuild; verify field placement texture reuse). Keep Indirect lighting strength at 1. Compare day and night, including shadowed areas; probe-enabled grass should follow the same changing incident SH as nearby probe-enabled reference objects, subject to normal and albedo differences. No sun-intensity scaling is expected. Check native, regional, explicit and surface-field carriers, including canopy if enabled. Probe sampling remains per renderer, not per root. Save/reopen and discard a probe-mode rebuild; confirm the saved renderer settings are restored.

### Fine blade detail

- For ribbon grass, set Species > Fine blade detail to 0, .5 and 1. Compare the same saved near-view framing, then move back through the near/mid transition and to subpixel coverage. Verify longitudinal midrib contrast and subtle edges, no added emissive/specular lobe, no aliasing or stereo instability; detail disappears at distance. Verify off/on output has identical roots, geometry, depth and shadows. Test mixed explicit-root species, paired field species, triangle records, and a mix with flowers (non-ribbon geometry should remain unchanged). Detail-only surface field rebuild must retain packed texture identity; save/reopen. Profile D3D11 in VR with detail disabled/enabled before recommending a production strength.

### Experimental energy balance

- Compare the same grass in daylight, shadow, dusk and night using Appearance > Energy-balanced lighting. Keep Indirect lighting strength at 1 and use current scene probes when appropriate. Sweep wrap, specular and transmission independently. Verify zero incident light yields zero lighting before fog, with no sun-derived ambient scaling. Verify canopy handoff with Match blade settings. Compare legacy lighting with toggle off; it must remain unchanged. This is approximate angular-mean normalization and lobe budgeting, not a measured energy-conserving leaf BRDF. Artistic transmission shadow override and HDR indirect gain still intentionally allow nonphysical results.

- For preview.71, compare flat ambient (isotropic SH) and a strongly directional sky/ground probe with the sun disabled. The energy-balanced variant should retain flat-probe brightness relative to preview.70, respond symmetrically to either blade face under directional probes and converge to the existing ground response with the normal-detail fade. Verify gamma and linear color spaces, realtime day/night probes, and canopy transitions. Inherited valid ground lightmaps still replace the scene probe; the Light Volumes replacement/additive modes remain unchanged. No LPPV or runtime scripts.

### Preview.72 — thin-leaf scattering

- Enable Energy-balanced lighting and Transmission independently. Under a single moving sun, compare front-light, backlight and grazing angles with Strength 0, .35, .65 and 1, white and green transmission colour, and specular on/off. A resolved leaf should increasingly transmit rather than reflect as Strength rises; it must not gain light in an unlit scene. Power controls the forward peak above a broad transmitted component. Compare the existing legacy toggle-off appearance as a control.
- With the sun disabled, use strongly directional realtime GI probes and the additive/replacement Light Volumes fixtures. Rotate around grass, test both faces and edge-on views, stereo, near-to-far normal fade, gamma/linear rendering. White transmission colour preserves isotropic SH for any split before the Fresnel reserve; tint absorbs selected channels. Check valid baked lightmap replacement separately (not directional thin-leaf GI). Compare fine detail off/on close up against the light; the midrib should transmit slightly less, with no change to silhouette or distant grass. Profile shader variants, vertex cost and fragment cost in VR; no actual GPU timings are claimed by the CPU model.

### Preview.73 — filtered blade microstructure

- Use the same ribbon species with Fine blade detail 0 and 1, balanced transmission on and off. Examine broad blades close enough to resolve the midrib and two subtle lateral veins. Slowly move sideways and dolly back, including strongly foreshortened blades and tapering tips. Check left/right eye, MSAA and render scale (including reduced render scale); fine veins must vanish before they become unstable. At fixed distance and screen position compare zero detail with fully unresolved detail. No extra shadow/depth work, opacity changes or material permutations are intended. Profile the enabled near variant, including fragment derivatives, before enabling it on production grass.

### Preview.74 — rough-surface reflection budget

- With energy balance and transmission enabled, sweep the sun/view through grazing angles at roughness .4, .6 and 1. Compare against preview.73: backlit grass should retain scattering at grazing angles rather than lose nearly all its non-specular light to smooth-interface Fresnel. Specular-only output should remain unchanged for the same material, geometry and light. Test Highlight filtering at 0/1, far ribbon LOD, whole-plant fade and the canopy handoff. Compare unlit output and diffuse-only/specular-disabled endpoints. No new textures, varyings or shadow work; measure enabled vertex cost in Unity/VR, and check both gamma and linear projects. The fit is an approximate budget, not a complete BRDF/BTDF or a guarantee of exact energy conservation under wrapped lighting.
